using System.Text.RegularExpressions;

namespace WhaleChat;

/// <summary>
/// 固定句式黑名单。
/// 这些是模型在"克制型人设"里极易复读的套话（"这句话稳""比之前的都重""我记下了""我不拦"…），
/// 一旦出现，整句话立刻失去人味。命中就重写一次，重写还中就直接放弃这条（输出 …，插件不发送）。
/// </summary>
public static class PhraseGuard
{
    static readonly string[] Banned =
    {
        "这句话稳", "比之前的都", "我记下了", "我记住了", "我记着", "这个账我记住",
        "我守着", "问别人还是问自己", "什么心思都写着", "接的漂亮", "这句话接的漂亮",
        "这句话我不接", "我不接", "没接你的", "这话我留着", "他记得这事",
        "我不拦", "我不催", "回去睡", "认下来", "认得实", "认这个", "收不回去",
        "你且挂量", "你挂量", "这话是ta告诉你的",
        // 破角色 / 元认知类：一旦出现就是穿帮
        "已读乱回", "AI 在", "AI在", "作为AI", "我是AI", "人工智能", "语言模型", "大模型",
        "机器人", "程序设定", "提示词", "我刚才就嘴上一句", "我乱说的"
    };

    // 模板化对比句：比之前的都X / xx 比 xx 沉
    static readonly Regex[] Patterns =
    {
        new(@"比之前[^，。！？]{0,4}都(重|轻|强|稳|平)"),
        new(@"[^，。！？]{1,4}比[^，。！？]{1,4}(沉|重|稳|轻|强)")
    };

    public static bool IsBanned(string reply)
    {
        if (string.IsNullOrWhiteSpace(reply) || reply == "…") return false;
        foreach (var p in Banned)
            if (reply.Contains(p, StringComparison.Ordinal)) return true;
        foreach (var rx in Patterns)
            if (rx.IsMatch(reply)) return true;
        return false;
    }

    /// <summary>给模型的重写指令：点名禁用句式，要求换一句正常的话。</summary>
    public const string RewriteHint =
        "这一句用了套话（比如“这句话稳”“比之前的都重”“我记下了”“我不拦”“接的漂亮”这类），必须换掉：" +
        "不要用对比式句型，不要用“记下了/记住了/我记着”，不要用“我不拦/我不催”，不要说“这句话接的漂亮”。" +
        "换成一个正常、具体、像队友随口说的话；仍然最多两句48字符，只输出发言。";
}
