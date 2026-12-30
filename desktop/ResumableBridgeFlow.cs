namespace WhaleChat;

// Opt-in addon cursor: complete-byte checksum plus the exact partial-byte digits.
// A suppressed batch is resumed only after a new, stable snapshot and the normal
// native input guard both permit it. No key/focus protection is bypassed.
internal static class ResumableBridgeFlow
{
 internal static int Cursor(Packet p,string text,int[] symbols,int digits,int[] sums,int nonce)
 {
  if(p.receiverCursorVersion!=1||!string.IsNullOrEmpty(p.bridgeError))throw new InvalidOperationException("Resume cursor unavailable");
  if(p.bridgeReadyNonce==nonce&&!p.receiverOpen) {
   int check=int.Parse(text.Split(';')[^1].TrimEnd('!'));
   if(p.bridgeReadyChecksum!=check||p.receiverProgressChecksum!=sums[text.Length])throw new InvalidOperationException("Prepared cursor mismatch");
   return symbols.Length;
  }
  int n=p.receiverLength,d=p.receiverDigits;
  if(!p.receiverOpen||n<0||n>=text.Length||d<0||d>=digits||p.receiverProgressChecksum!=sums[n])throw new InvalidOperationException("Resume prefix mismatch");
  int radix=digits==8?2:4,value=0;
  for(int i=0;i<d;i++)value=value*radix+symbols[n*digits+i];
  if(p.receiverPartial!=value)throw new InvalidOperationException("Resume partial digit mismatch");
  return n*digits+d;
 }
 internal static async Task Transfer(string text,Packet source,Func<Packet?> read,Func<Packet,bool> clear,Func<bool> enabled,
  Action<(ushort key,bool up)[]> write,Func<Task> delay,Action<int,int,int,int>? progress,Func<bool>? interrupted)
 {
  int radix=source.bridgeDataKeys.Length;
  if(radix is not (2 or 4))throw new InvalidDataException("Unsupported resumable alphabet");
  int digits=radix==2?8:4,nonce=int.Parse(text.Split(';')[2]);
  int[] symbols=BridgeInputPolicy.Symbols(text,true,radix).ToArray(),sums=new int[text.Length+1];
  for(int i=0;i<text.Length;i++)sums[i+1]=(sums[i]+text[i]*(i+1))%65536;
  int acknowledged=0,submitted=0,stable=-1;double barrier=-1;bool recovering=false;
  long lastProgress=Environment.TickCount64;int polls=0;
  while(true) {
   if(!enabled())throw new OperationCanceledException("Bridge paused");
   bool cut=interrupted?.Invoke()==true;
   if(cut){recovering=true;stable=-1;barrier=-1;}
   var p=read();
   if(p!=null) {
    if(!BridgeFlow.SameTransfer(p,source,nonce)||p.professionBusy)throw new InvalidOperationException("Resume session/request/map changed");
    int cursor=Cursor(p,text,symbols,digits,sums,nonce);
    if(cursor<acknowledged||cursor>submitted)throw new InvalidOperationException("Resume cursor outside submitted prefix");
    if(cursor>acknowledged){acknowledged=cursor;lastProgress=Environment.TickCount64;polls=0;}
    if(cursor==symbols.Length)return;
    if(recovering&&barrier<0)barrier=p.inputSample;
    bool safe=!p.typing&&clear(p);
    // Wait out the interrupted native queue. Never append to an unverified byte.
    bool settled=recovering&&safe&&p.inputSample>barrier&&stable==cursor;
    if(safe&&((!recovering&&cursor==submitted)||settled)) {
     recovering=false;stable=-1;
     int count=Math.Min(32,symbols.Length-cursor);
     var strokes=symbols.Skip(cursor).Take(count).SelectMany(i=>Native.ReceiverStrokePlan(source.bridgeDataKeys[i].key,0)).ToArray();
     if(!enabled())throw new OperationCanceledException("Bridge paused");
     try {write(strokes);submitted=cursor+count;progress?.Invoke(nonce,count/digits,submitted/digits,strokes.Length);}
     catch(NativeInputNotStartedException){submitted=cursor;recovering=true;barrier=p.inputSample;stable=-1;}
    } else if(recovering)stable=cursor;
   }
   // A longer read-only recovery window retains progress; it is not a send delay.
   if(++polls>1500||Environment.TickCount64-lastProgress>=30000)throw new TimeoutException("Resume waiting for verified safe cursor");
   await delay();
  }
 }
}
