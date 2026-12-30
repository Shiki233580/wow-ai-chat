namespace WhaleChat;
public static class CharacterBinding
{
    // Exact, realm-qualified identities. The legacy primary identity stays allowed.
    public static bool Allows(Config c,string? player) => !string.IsNullOrWhiteSpace(player)
        && (string.Equals(c.character,player,StringComparison.Ordinal)
            || (c.characterWhitelist??[]).Contains(player,StringComparer.Ordinal));
    public static string Identity(Config c,Packet p) {
        // Empty player is used only by offline/API-only fixtures; Native.Read rejects it.
        if(string.IsNullOrEmpty(p.player))return c.character;
        if(!Allows(c,p.player))throw new InvalidDataException("Character not allowed");
        return p.player;
    }
}
internal static class CharacterBindingTests
{
 internal static void Run(Action<string,bool> check) {
    var c=new Config{character="Old-Realm",characterWhitelist=["Old-Realm","New-Realm"]};
    foreach(var name in new[]{"Old-Realm","New-Realm"}) {
        var p=new Packet{player=name,generationMode="whisper",channel="WHISPER",text="谢谢",recent=[new(name,"在呢"),new("Peer","谢谢")]};
        check("allow explicit identity "+name,CharacterBinding.Allows(c,name));
        check("prompt follows active identity "+name,ChatApi.SystemPrompt(c,p).Contains("当前绑定角色："+name+"。"));
        check("closing detection follows active identity "+name,ChatApi.CanWhisperStaySilent(c,p));
        var pin=c.PinCharacter(name);
        check("command connection pinned to source "+name,CharacterBinding.Allows(pin,name)&&!CharacterBinding.Allows(pin,name=="Old-Realm"?"New-Realm":"Old-Realm"));
    }
    foreach(var name in new[]{""," ","Other-Realm","New-OtherRealm","new-Realm","*"})check("reject unlisted identity "+name,!CharacterBinding.Allows(c,name));
    check("pin never mutates shared config",c.character=="Old-Realm"&&c.characterWhitelist.Length==2);
    var a=new Packet{player="Old-Realm",channel="SAY"};var b=new Packet{player="New-Realm",channel="SAY"};
    check("draft memories isolate characters",ChatApi.MemoryScope(c,a)!=ChatApi.MemoryScope(c,b));
    check("legacy primary still works",CharacterBinding.Allows(new Config{character="Old-Realm"},"Old-Realm"));
    check("null whitelist fails closed",!CharacterBinding.Allows(new Config{character="Old-Realm",characterWhitelist=null!},"New-Realm"));
    bool denied=false;try{ChatApi.SystemPrompt(c,new Packet{player="Other-Realm"});}catch(InvalidDataException){denied=true;}
    check("unlisted identity cannot generate under another persona",denied);
 }
}
