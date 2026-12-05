// Runs the mod's real DialogueComposer over the shipped text library and prints whole appraisal
// sessions, start to finish, for review. Nothing here writes to the game or the mod assets.
//   dialogue-check <assets/Text folder> [seed]
using System;
using System.Collections.Generic;
using System.Linq;
using TakamatsuPet;

Console.OutputEncoding = new System.Text.UTF8Encoding(false);
string folder = args[0];
int seed = args.Length > 1 ? int.Parse(args[1]) : 20261130;
if (!TextLibrary.ReloadFrom(folder))
{
    Console.Error.WriteLine("text library failed to load");
    return 1;
}
Console.WriteLine($"文本库：{TextLibrary.PoolCount} 池 / {TextLibrary.TextCount} 条；角色 {TextLibrary.CharacterId}（覆盖池 {TextLibrary.CharacterPoolCount}）");
Console.WriteLine();

GameItem Item(string name, params string[] tags)
{
    var item = new GameItem { name = name, identifier = name };
    foreach (string tag in tags) item.Tags.Add(tag);
    return item;
}

AppraisalEntry Entry(GameItem item, Verdict verdict, string issue = "")
    => new AppraisalEntry { Item = item, Verdict = verdict, Issue = issue };

var cigaretteFake = Item("香烟", "CIGARETTE_TAG", "CIGARETTE_LETTERING_ISSUE", "CIGARETTE_SEAL_ISSUE");
var cigaretteReal = Item("香烟", "CIGARETTE_TAG");
var stampFake = Item("邮票", "FOOD_STAMP_TAG", "STAMP_AMOUNT_ISSUE", "STAMP_CHIP_ISSUE");
var stampReal = Item("邮票", "FOOD_STAMP_TAG");
var injectorExpired = Item("注射器", "INS_INJECTOR_TAG", "ISSUE_INDICATOR");
var injectorFake = Item("注射器", "INS_INJECTOR_TAG", "ISSUE_LABEL", "ISSUE_SERIAL");
var ribwichFake = Item("肋排三明治", "RIBWICH_TAG", "RIBWICH_PRODUCTION_MONTH_TAG");
var ribwichReal = Item("肋排三明治", "RIBWICH_TAG");
var unknownItem = Item("机械手", "INSPECTABLE_TAG");

var sessions = new (string Title, DialogueLocation Location, PetMood Mood, AppraisalEntry[] Entries)[]
{
    ("客人一批货：3 真 1 假 1 异常 1 看不出来（吃饱）", DialogueLocation.Customer, PetMood.Fed, new[]
    {
        Entry(cigaretteReal, Verdict.Genuine),
        Entry(stampReal, Verdict.Genuine),
        Entry(ribwichReal, Verdict.Genuine),
        Entry(cigaretteFake, Verdict.Fake, "文字不对、封条不对。"),
        Entry(injectorExpired, Verdict.OtherIssue, "已过期；指示灯异常。"),
        Entry(unknownItem, Verdict.Unknown, "它是可检查物品，但还没有对应的识别规则。"),
    }),
    ("同一批货，饿到极点（语气权重最高）", DialogueLocation.Customer, PetMood.Starving, new[]
    {
        Entry(cigaretteReal, Verdict.Genuine),
        Entry(stampReal, Verdict.Genuine),
        Entry(ribwichReal, Verdict.Genuine),
        Entry(cigaretteFake, Verdict.Fake, "文字不对、封条不对。"),
        Entry(injectorExpired, Verdict.OtherIssue, "已过期；指示灯异常。"),
        Entry(unknownItem, Verdict.Unknown, "它是可检查物品，但还没有对应的识别规则。"),
    }),
    ("每日桌面检查：全真（有点饿）", DialogueLocation.Desk, PetMood.Hungry, new[]
    {
        Entry(stampReal, Verdict.Genuine),
        Entry(ribwichReal, Verdict.Genuine),
        Entry(cigaretteReal, Verdict.Genuine),
    }),
    ("每日桌面检查：全假（吃饱）", DialogueLocation.Desk, PetMood.Fed, new[]
    {
        Entry(stampFake, Verdict.Fake, "面额不对、芯片不对。"),
        Entry(injectorFake, Verdict.Fake, "厂商或型号写法不对、序列号异常。"),
        Entry(ribwichFake, Verdict.Fake, "生产日期不对、厂号不对。"),
    }),
    ("主动检查手上这一件：假香烟（吃饱）", DialogueLocation.Manual, PetMood.Fed, new[]
    {
        Entry(cigaretteFake, Verdict.Fake, "文字不对、封条不对。"),
    }),
    ("客人一批货：全真（饿到极点）", DialogueLocation.Customer, PetMood.Starving, new[]
    {
        Entry(cigaretteReal, Verdict.Genuine),
        Entry(stampReal, Verdict.Genuine),
    }),
};

foreach (var (title, location, mood, entries) in sessions)
{
    var summary = new AppraisalSummary { Entries = entries.ToList() };
    var composer = new DialogueComposer(seed);
    Console.WriteLine($"════ {title} ════");
    Console.WriteLine("[开场·汇总] " + composer.ComposeSummary(summary, location, mood));
    int index = 1;
    foreach (var entry in entries)
    {
        Console.WriteLine($"[第 {index++} 件] " + composer.ComposeEntry(entry, location, mood));
    }
    Console.WriteLine("[结束] （气泡收起，无台词；企鹅走回桌面）");
    Console.WriteLine();
}

// Part-level goods: entries below mirror what AppraisalEngine.Inspect* produces (tag -> issue),
// so the sentence patterns can be reviewed without the game assembly.
AppraisalEntry Part(string name, Verdict verdict, string issue, string memePool, long price = 0)
{
    var item = Item(name);
    item.Price = price;
    return new AppraisalEntry { Item = item, Verdict = verdict, Issue = issue, MemePool = memePool, PartLevel = verdict == Verdict.OtherIssue };
}

var partSessions = new (string Title, PetMood Mood, AppraisalEntry[] Entries)[]
{
    ("机械手：部位级＋建议报价", PetMood.Fed, new[]
    {
        Part("机械手", Verdict.OtherIssue, "接口说不清、外壳磨损。", "hand.issue.interface", 260),
        Part("机械手", Verdict.OtherIssue, "结构损伤。", "hand.issue.condition", 120),
        Part("机械手", Verdict.Genuine, "", null, 300),
    }),
    ("血浆电池：部位级＋建议报价", PetMood.Hungry, new[]
    {
        Part("血浆电池", Verdict.OtherIssue, "外壳裂了、螺丝露着。", "plasma.issue.crack", 180),
        Part("血浆电池", Verdict.OtherIssue, "纯度不够。", "plasma.issue.quality", 210),
    }),
    ("水：标好水卖沟渠水（假）＋铁锈水", PetMood.Fed, new[]
    {
        Part("瓶装水", Verdict.Fake, "标的是基础水，实际是沟渠水。", "water.issue.gutterAsPremium"),
        Part("瓶装水", Verdict.OtherIssue, "铁锈水，铁锈没滤干净。", "water.issue.rust"),
    }),
    ("浆果与导航：部位级", PetMood.Starving, new[]
    {
        Part("浆果", Verdict.OtherIssue, "发霉了。", null),
        Part("浆果", Verdict.OtherIssue, "没熟透。", null),
        Part("导航单元", Verdict.OtherIssue, "开不了机。", null, 260),
    }),
};
foreach (var (title, mood, entries) in partSessions)
{
    var composer = new DialogueComposer(seed);
    Console.WriteLine($"════ {title} ════");
    foreach (var entry in entries)
    {
        string text = composer.ComposeEntry(entry, DialogueLocation.Desk, mood);
        int correct = entry.Item.name switch
        {
            "机械手" => 300,
            "血浆电池" => 300,
            "导航单元" => 500,
            _ => 0
        };
        long current = entry.Item.Price;
        if (correct > 0 && current > 0 && Math.Abs(current - correct) >= 5)
        {
            text += " " + composer.ComposePrice(new PriceQuote
            {
                Current = current.ToString(),
                Correct = correct.ToString(),
                Delta = (current - correct).ToString()
            }, mood);
        }
        Console.WriteLine("[逐件] " + text);
    }
    Console.WriteLine();
}

// Merged genuine run (plan A): one bubble, the pet still points at each item.
{
    var composer = new DialogueComposer(seed);
    Console.WriteLine("════ 真品合并气泡（方案A） ════");
    Console.WriteLine("[合并] " + composer.ComposeGenuineGroup(new[] { "香烟", "邮票", "肋排三明治" }, DialogueLocation.Customer, PetMood.Fed));
    Console.WriteLine("[合并·饿] " + new DialogueComposer(seed + 1).ComposeGenuineGroup(new[] { "香烟", "邮票" }, DialogueLocation.Desk, PetMood.Starving));
    Console.WriteLine();
}

// Signature sentence coverage across seeds: fake always, genuine about half.
{
    Console.WriteLine("════ 一眼丁真句式抽查（假必带／真概率带） ════");
    for (int s = 1; s <= 6; s++)
    {
        var composer = new DialogueComposer(s);
        string fake = composer.ComposeEntryText("香烟", Verdict.Fake, "文字不对、封条不对。", "cigarette.issue.lettering", DialogueLocation.Customer, PetMood.Fed);
        string real = composer.ComposeEntryText("邮票", Verdict.Genuine, "", "stamp.genuine", DialogueLocation.Customer, PetMood.Fed);
        Console.WriteLine($"seed {s} 假: {fake}");
        Console.WriteLine($"seed {s} 真: {real}");
    }
}
return 0;
