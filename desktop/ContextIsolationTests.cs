using System.Text.Json;
namespace WhaleChat;
internal static class ContextIsolationTests
{
 internal static async Task Run(Action<string,bool> check)
 {
  var party=new Packet{channel="PARTY",generationMode="public",speaker="队友 甲服",
      text="是青山拿的钥匙",partyNames=["青山","青山客"]};
  using(var msg=JsonDocument.Parse(ChatApi.UserMessage(party))) {
   var root=msg.RootElement;
   check("party identifies a silent teammate without altering raw input",root.GetProperty("text").GetString()==party.text &&
         root.GetProperty("nameReadings")[0].GetString()=="是〔队友：青山〕拿的钥匙");
  }
  party.text="问青山客";party.channel="INSTANCE_CHAT";
  using(var msg=JsonDocument.Parse(ChatApi.UserMessage(party)))
   check("longest matching party name wins",msg.RootElement.GetProperty("nameReadings")[0].GetString()=="问〔队友：青山客〕");
  party.channel="SAY";
  check("name hints not sent outside the party",!ChatApi.UserMessage(party).Contains("nameReadings"));
  var old=new[]{new ChatLine("本人","集火碎裂的哨兵，别靠太近。"),new ChatLine("队友","奥术之谜有威胁。")};
  foreach(var mode in new[]{"signal","event"}) {
   var p=new Packet{generationMode=mode,text="我刚发出的信号：看这里",channel="PARTY",recent=old};
   using var body=JsonDocument.Parse(ChatApi.UserMessage(p));var doc=body.RootElement;
   check("proactive source isolation "+mode,doc.GetProperty("recent").GetArrayLength()==0 && doc.GetProperty("recentOwnReplies").GetArrayLength()==0);
   check("proactive current text retained "+mode,doc.GetProperty("text").GetString()==p.text);
   check("context filtering never mutates packet or routing "+mode,p.recent.Length==2&&p.channel=="PARTY");
   var sys=ChatApi.BuildPrompt(new Config(),p,["奥术之谜有威胁","碎裂的哨兵别靠近"],0);
   check("raw historical entities excluded from system prompt "+mode,!sys.Contains("奥术之谜")&&!sys.Contains("碎裂的哨兵"));
  }
  foreach(var mode in new[]{"whisper","public","reply","scene"}) {
   var p=new Packet{generationMode=mode,recent=Enumerable.Range(0,12).Select(i=>new ChatLine("peer",i.ToString())).ToArray()};
   using var b=JsonDocument.Parse(ChatApi.UserMessage(p));
   check("real conversation latest eight preserved "+mode,b.RootElement.GetProperty("recent").GetArrayLength()==8&&ChatApi.ContextForModel(p)[0].text=="4");
   check("unconfirmed drafts excluded from conversation "+mode,b.RootElement.GetProperty("recentOwnReplies").GetArrayLength()==0);
  }
  var config=new Config{character="本人"};var signal=new Packet{generationMode="signal",channel="PARTY",text="我刚发出的信号：看这里",recent=old};
  var chat=new Packet{generationMode="public",channel="PARTY"};
  check("draft memory separates signal and conversation",ChatApi.MemoryScope(config,signal)!=ChatApi.MemoryScope(config,chat));
  check("untargeted signal must not infer tactical intent",ChatApi.BuildPrompt(config,signal,[],0).Contains("不补怪名，不改成集火"));
  var attack=new Packet{generationMode="signal",text="我刚发出的信号：攻击：碎裂的哨兵"};
  check("explicit target still preserved",ChatApi.ExactSignalTarget(attack)=="碎裂的哨兵");
  check("tent special intent retained",ChatApi.TaskInstruction(new Packet{generationMode="signal",text="我正在展示自己放置的帐篷：资深冒险者的探险帐篷"}).Contains("欢迎来蹭"));
  var draft=new Packet{generationMode="scene",channel="CHANNEL",channelNumber=1,text="计生罢了",recent=[new("频道玩家","哪来的血精灵，那是70的种族") ]};
  using(var draftBody=JsonDocument.Parse(ChatApi.UserMessage(draft))) {
   check("scene draft text preserved exactly",draftBody.RootElement.GetProperty("text").GetString()=="计生罢了");
   check("scene receives selected channel transcript",draftBody.RootElement.GetProperty("recent")[0].GetProperty("text").GetString()==draft.recent[0].text);
  }
  var draftPrompt=ChatApi.BuildPrompt(new Config(),draft,["其他频道的旧草稿"],2);
  check("scene meaning takes priority over transcript",draftPrompt.Contains("最高优先级的主题")&&draftPrompt.Contains("不擅自展开缩写"));
  check("scene no forced invented personal encounter",!draftPrompt.Contains("场景描述是你的遭遇")&&draftPrompt.Contains("不一定是已发生的遭遇"));
  check("scene no random tone or draft leakage",!draftPrompt.Contains("可选语气")&&!draftPrompt.Contains("其他频道的旧草稿"));
  int draftCalls=0;object? draftLog=null;
  var polished=await new ChatApi(new Config(),(k,v)=>{if(k=="request")draftLog=v;},null,(_,_)=>{draftCalls++;return Task.FromResult("计生罢了。");}).Generate(draft);
  using(var draftRequest=JsonDocument.Parse(JsonSerializer.Serialize(draftLog)))
   check("scene Generate retains actual channel context",draftRequest.RootElement.GetProperty("recent").GetArrayLength()==1);
  check("scene single mock completion preserves short draft",draftCalls==1&&polished.text=="计生罢了。");
  object? logged=null;int calls=0;
  await new ChatApi(config,(k,v)=>{if(k=="request")logged=v;},null,(_,_)=>{calls++;return Task.FromResult("看这边，鲸鲸指给你们看。 ");}).Generate(signal);
  using var log=JsonDocument.Parse(JsonSerializer.Serialize(logged));
  check("generation consumes filtered context without extra API call",calls==1&&log.RootElement.GetProperty("recent").GetArrayLength()==0);
 }
}
