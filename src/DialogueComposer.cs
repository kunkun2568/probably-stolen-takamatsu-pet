using System;
using System.Collections.Generic;

namespace TakamatsuPet
{
    internal enum DialogueLocation
    {
        Customer,
        Desk,
        Manual
    }

    internal sealed class PriceQuote
    {
        internal string Current { get; set; }
        internal string Correct { get; set; }
        internal string Delta { get; set; }
    }

    internal sealed class DialogueComposer
    {
        private readonly System.Random random;
        private readonly HashSet<string> usedMemes = new HashSet<string>();
        private readonly HashSet<string> missingLogged = new HashSet<string>();
        private string lastLead;
        private string lastMiddle;
        private string lastTail;

        internal DialogueComposer()
        {
            random = new System.Random();
        }

        internal DialogueComposer(int seed)
        {
            random = new System.Random(seed);
        }

        internal string ComposeSummary(AppraisalSummary summary, DialogueLocation location, PetMood mood)
        {
            int genuine = 0, fake = 0, other = 0, unknown = 0, notApplicable = 0;
            if (summary?.Entries != null)
            {
                foreach (AppraisalEntry entry in summary.Entries)
                {
                    if (entry == null)
                    {
                        continue;
                    }
                    switch (entry.Verdict)
                    {
                        case Verdict.Genuine: genuine++; break;
                        case Verdict.Fake: fake++; break;
                        case Verdict.OtherIssue: other++; break;
                        case Verdict.Unknown: unknown++; break;
                        default: notApplicable++; break;
                    }
                }
            }
            return ComposeSummaryCounts(genuine, fake, other, unknown, notApplicable, location, mood);
        }

        internal string ComposeSummaryCounts(int genuine, int fake, int other, int unknown, int notApplicable, DialogueLocation location, PetMood mood)
        {
            int weight = HungerMath.ProfanityWeight(mood);
            if (genuine + fake + other + unknown + notApplicable <= 0)
            {
                return Pick("summary.empty") ?? "这里没有需要检查的物品。";
            }
            if (location == DialogueLocation.Manual)
            {
                return Pick("manual.start") ?? "你手上这个，我来看。";
            }
            if (genuine == 0 && fake == 0)
            {
                // Part-level/unknown goods have no true/false count; saying "0 真 0 假" is noise.
                // Keep the whole status line as one voiced pool entry (no appended counts).
                return Pick("summary.statusOnly") ?? "这批不看真假，只看状况。";
            }

            string prefix = location == DialogueLocation.Customer ? "summary.customer" : "summary.desk";
            string text;
            if (fake == 0 && other == 0 && unknown == 0 && notApplicable == 0)
            {
                text = Pick(prefix + ".allGenuine") ?? FactualHeader(location, genuine, fake, other, unknown, notApplicable);
            }
            else if (genuine == 0 && other == 0 && unknown == 0 && notApplicable == 0)
            {
                text = Pick(prefix + ".allFake") ?? FactualHeader(location, genuine, fake, other, unknown, notApplicable);
            }
            else
            {
                text = Pick(prefix);
                if (text == null)
                {
                    text = FactualHeader(location, genuine, fake, other, unknown, notApplicable);
                }
                else
                {
                    text = Fill(text, new Dictionary<string, string>
                    {
                        ["真"] = genuine.ToString(),
                        ["假"] = fake.ToString()
                    });
                    text = AppendExtraCounts(text, other, unknown, notApplicable);
                }
            }
            var inserts = new List<string>();
            AddInsert(inserts, SummaryLead(genuine, fake, other, unknown, weight));
            AddInsert(inserts, SummaryTail(genuine, fake, other, unknown, weight));
            return AssembleSummary(text, inserts);
        }

        // The one line that runs before anything else when a customer is an augmented human.
        // The pool holds whole sentences, so each one is a single voice clip.
        internal string ComposeAugIdentify()
        {
            string text = Pick("aug.identify");
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }

        internal string ComposeEntry(AppraisalEntry entry, DialogueLocation location, PetMood mood)
        {
            if (entry == null)
            {
                return "这件物品：暂时看不出来。";
            }
            string name = entry.Item != null ? entry.Name : "这件物品";
            string itemKey = DetectItemKey(entry.Item);
            string memePool = entry.MemePool ?? SelectMemePool(itemKey, entry.Verdict, entry.Issue, tag => entry.Item != null && entry.Item.IsTag(tag));
            // A worn-but-genuine part must not be called a counterfeit by a pun insert.
            if (entry.PartLevel && entry.Verdict != Verdict.Fake)
            {
                memePool = null;
            }
            string verdictPool = entry.PartLevel && entry.Verdict == Verdict.OtherIssue ? "verdict.partIssue" : null;
            return ComposeEntryText(name, entry.Verdict, entry.Issue, memePool, location, mood, verdictPool);
        }

        // One bubble for a run of genuine goods; the pet still walks to and marks each of them.
        internal string ComposeGenuineGroup(IReadOnlyList<string> names, DialogueLocation location, PetMood mood)
        {
            string joined = names == null || names.Count == 0 ? "这几件" : string.Join("、", names);
            string verdict = Pick("group.genuine") ?? Pick("verdict.genuine") ?? "货真价实。";
            int weight = HungerMath.ProfanityWeight(mood);
            var inserts = new List<string>();
            AddInsert(inserts, EntryLead(Verdict.Genuine, weight));
            AddInsert(inserts, EntryTail(Verdict.Genuine, weight));
            return Assemble(joined + "：" + verdict, "", inserts);
        }

        internal string ComposeEntryText(string name, Verdict verdict, string issue, string memePool, DialogueLocation location, PetMood mood, string verdictPool = null)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                name = "这件物品";
            }
            int weight = HungerMath.ProfanityWeight(mood);
            // A meme is itself a complete 鉴定句 ("义眼丁真，鉴定为：……"). Using it as the
            // verdict instead of adding it to the fixed "一眼丁真，鉴定为：……" sentence avoids
            // repeating the signature twice in one bubble: 食品券：义眼丁真，鉴定为：……。
            string meme = TryMeme(memePool, verdict, weight);
            string verdictText = meme ?? VerdictSentence(verdict, issue, verdictPool);
            string fact = name + "：" + verdictText;
            var inserts = new List<string>();
            AddInsert(inserts, EntryLead(verdict, weight));
            AddInsert(inserts, EntryMiddle(verdict, weight));
            AddInsert(inserts, EntryTail(verdict, weight));
            AddInsert(inserts, SwearInsert(verdict, weight));
            // The penguin's catchphrases have original clips in the asset library; giving them a
            // guaranteed slot raises how often the source audio is heard instead of synthesis.
            string catchphrase = Catchphrase();
            string body = Assemble(fact, issue ?? "", inserts);
            return catchphrase.Length > 0 ? catchphrase + " " + body : body;
        }

        // 咕咕嘎嘎 / hey are the character's verbal tics; they appear often and play original audio.
        private string Catchphrase()
        {
            if (random.NextDouble() >= 0.5)
            {
                return "";
            }
            string text = Pick("catchphrase");
            return text == null ? "" : text;
        }

        // The character swear pool, graded by mood: light grumbles when peckish, harmonic puns at
        // obvious fakes, strong words only when starving. Never aimed at the player as daily speech.
        private string SwearInsert(Verdict verdict, int weight)
        {
            if (weight <= 0 || verdict == Verdict.Genuine)
            {
                return "";
            }
            string pool = null;
            if (weight >= 3 && random.NextDouble() < 0.25)
            {
                pool = "swear.strong";
            }
            else if (verdict == Verdict.Fake && random.NextDouble() < 0.35)
            {
                pool = "swear.harmonic";
            }
            else if (random.NextDouble() < 0.25)
            {
                pool = "swear.light";
            }
            if (pool == null)
            {
                return "";
            }
            string text = Pick(pool);
            return text == null || text == lastTail ? "" : text;
        }

        // The signature sentence is rule-guaranteed for fakes and probabilistic for genuine goods;
        // the pool supplies the phrase after the colon, so the wording still varies.
        private string VerdictSentence(Verdict verdict, string issue, string poolOverride)
        {
            if (verdict == Verdict.Fake)
            {
                string phrase = Pick("signature.fake") ?? "以假乱真";
                return "一眼丁真，鉴定为：" + phrase.TrimEnd('。', '.') + "。";
            }
            if (verdict == Verdict.Genuine && random.NextDouble() < 0.5)
            {
                return "一眼丁真，鉴定为：货真价实。";
            }
            if (verdict == Verdict.Unknown)
            {
                string pool = issue != null && issue.StartsWith("读取鉴定数据时出错") ? "signature.error" : "signature.unknown";
                return Pick(pool) ?? FallbackVerdict(verdict);
            }
            if (verdict == Verdict.NotApplicable)
            {
                return Pick("signature.notApplicable") ?? FallbackVerdict(verdict);
            }
            return Pick(poolOverride ?? VerdictPool(verdict, issue)) ?? FallbackVerdict(verdict);
        }

        private static void AddInsert(List<string> inserts, string text)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                inserts.Add(text);
            }
        }

        private string Assemble(string left, string right, List<string> inserts)
        {
            Shuffle(inserts);
            var positions = new List<int> { 0, 1, 2 };
            Shuffle(positions);
            var slots = new[] { "", "", "" };
            int count = Math.Min(1, inserts.Count);
            for (int i = 0; i < count; i++)
            {
                slots[positions[i]] = inserts[i];
            }
            string result = slots[0] + left;
            if (slots[1].Length > 0)
            {
                result += " " + slots[1];
            }
            if (!string.IsNullOrWhiteSpace(right))
            {
                result += " " + right;
            }
            if (slots[2].Length > 0)
            {
                result += " " + slots[2];
            }
            return result;
        }

        // A summary insert goes before or after the whole sentence. Splitting the sentence at a
        // comma used to put a lead inside it, which broke the pool entry into halves the voice
        // dictionary can no longer match as one clip.
        private string AssembleSummary(string text, List<string> inserts)
        {
            return Assemble(text, "", inserts);
        }

        private void Shuffle<T>(List<T> values)
        {
            for (int i = values.Count - 1; i > 0; i--)
            {
                int other = random.Next(i + 1);
                T value = values[i];
                values[i] = values[other];
                values[other] = value;
            }
        }

        internal string ComposePrice(PriceQuote quote, PetMood mood)
        {
            bool hasCurrent = !string.IsNullOrWhiteSpace(quote?.Current);
            bool hasCorrect = !string.IsNullOrWhiteSpace(quote?.Correct);
            bool hasDelta = !string.IsNullOrWhiteSpace(quote?.Delta);
            string pool;
            var values = new Dictionary<string, string>();
            if (hasCurrent && hasCorrect && hasDelta)
            {
                pool = "price.delta";
                values["current"] = quote.Current;
                values["correct"] = quote.Correct;
                values["delta"] = quote.Delta;
            }
            else if (hasCurrent && hasCorrect)
            {
                pool = "price.incorrect";
                values["current"] = quote.Current;
                values["correct"] = quote.Correct;
            }
            else if (hasCurrent)
            {
                pool = "price.correct";
                values["current"] = quote.Current;
            }
            else
            {
                pool = "price.unavailable";
            }

            string text = Pick(pool);
            if (text != null)
            {
                text = Fill(text, values);
            }
            if (text == null || text.Contains("{"))
            {
                text = Pick("price.unavailable") ?? "这件还拿不到合理价，先不填数字。";
            }
            return text;
        }

        internal static string DetectItemKey(GameItem item)
        {
            if (item == null)
            {
                return null;
            }
            if (item.IsTag("CIGARETTE_TAG"))
            {
                return "cigarette";
            }
            if (item.IsTag("FOOD_STAMP_TAG"))
            {
                return "stamp";
            }
            if (item.IsTag("INS_INJECTOR_TAG"))
            {
                return "injector";
            }
            if (item.IsTag("RIBWICH_TAG"))
            {
                return "ribwich";
            }
            return null;
        }

        internal static string SelectMemePool(string itemKey, Verdict verdict, string issue, Func<string, bool> hasTag)
        {
            if (itemKey == null)
            {
                return null;
            }
            if (verdict == Verdict.Genuine)
            {
                return itemKey + ".genuine";
            }
            if (verdict == Verdict.OtherIssue)
            {
                if (itemKey == "injector" && issue != null)
                {
                    if (issue.StartsWith("已过期"))
                    {
                        return "injector.expired";
                    }
                    if (issue.StartsWith("已不可使用"))
                    {
                        return "injector.unusable";
                    }
                }
                return null;
            }
            if (verdict != Verdict.Fake)
            {
                return null;
            }
            string suffix = IssueSuffix(itemKey, hasTag);
            return suffix != null ? itemKey + ".issue." + suffix : itemKey + ".fake";
        }

        private static readonly (string Item, string Tag, string Suffix)[] IssueTags =
        {
            ("cigarette", "CIGARETTE_LETTERING_ISSUE", "lettering"),
            ("cigarette", "CIGARETTE_COLOR_ISSUE", "color"),
            ("cigarette", "CIGARETTE_SEAL_ISSUE", "seal"),
            ("cigarette", "CIGARETTE_LOGO_ISSUE", "logo"),
            ("cigarette", "CIGARETTE_BOX_ISSUE", "box"),
            ("stamp", "STAMP_LETTERING_ISSUE", "lettering"),
            ("stamp", "STAMP_LOGO_ISSUE", "logo"),
            ("stamp", "STAMP_SEAL_ISSUE", "seal"),
            ("stamp", "STAMP_AMOUNT_ISSUE", "amount"),
            ("stamp", "STAMP_CHIP_ISSUE", "chip"),
            ("injector", "ISSUE_INDICATOR", "indicator"),
            ("injector", "ISSUE_LABEL", "label"),
            ("injector", "ISSUE_SERIAL", "serial"),
            ("injector", "ISSUE_COLOR", "color")
        };

        private static string IssueSuffix(string itemKey, Func<string, bool> hasTag)
        {
            if (hasTag == null)
            {
                return null;
            }
            foreach (var mapping in IssueTags)
            {
                if (mapping.Item == itemKey && hasTag(mapping.Tag))
                {
                    return mapping.Suffix;
                }
            }
            return null;
        }

        private string TryMeme(string memePool, Verdict verdict, int weight)
        {
            if (memePool == null || verdict == Verdict.Unknown || verdict == Verdict.NotApplicable)
            {
                return null;
            }
            if (random.NextDouble() >= MemeChance(verdict, weight))
            {
                return null;
            }
            string text = Pick(memePool);
            if (text == null || usedMemes.Contains(text))
            {
                return null;
            }
            usedMemes.Add(text);
            return text;
        }

        private static double MemeChance(Verdict verdict, int weight)
        {
            if (verdict == Verdict.Genuine)
            {
                return 0.12;
            }
            if (verdict == Verdict.OtherIssue)
            {
                return 0.5;
            }
            return weight >= 3 ? 0.85 : weight >= 1 ? 0.6 : 0.35;
        }

        private string EntryLead(Verdict verdict, int weight)
        {
            if (random.NextDouble() >= (weight == 0 ? 0.3 : 0.6))
            {
                return "";
            }
            string text = Pick(LeadPool(verdict, weight));
            if (text == null || text == lastLead)
            {
                return "";
            }
            lastLead = text;
            return text;
        }

        private string EntryMiddle(Verdict verdict, int weight)
        {
            if (random.NextDouble() >= (weight == 0 ? 0.2 : 0.3))
            {
                return "";
            }
            string pool = verdict == Verdict.Fake || verdict == Verdict.OtherIssue ? "middle.fake" : "middle.calm";
            string text = Pick(pool);
            if (text == null || text == lastMiddle)
            {
                return "";
            }
            lastMiddle = text;
            return text;
        }

        private string EntryTail(Verdict verdict, int weight)
        {
            if (random.NextDouble() >= (weight == 0 ? 0.4 : 0.5))
            {
                return "";
            }
            string text = Pick(TailPool(verdict));
            if (text == null || text == lastTail)
            {
                return "";
            }
            lastTail = text;
            return text;
        }

        private string SummaryLead(int genuine, int fake, int other, int unknown, int weight)
        {
            if (random.NextDouble() >= (weight == 0 ? 0.3 : 0.6))
            {
                return "";
            }
            string pool;
            if (unknown > 0 && fake == 0 && other == 0)
            {
                pool = "lead.unknown";
            }
            else if (fake > 0 || other > 0)
            {
                pool = weight >= 1 ? "lead.fake" : "lead.calm";
            }
            else
            {
                pool = "lead.genuine";
            }
            string text = Pick(pool);
            if (text == null || text == lastLead)
            {
                return "";
            }
            lastLead = text;
            return text;
        }

        private string SummaryTail(int genuine, int fake, int other, int unknown, int weight)
        {
            if (random.NextDouble() >= (weight == 0 ? 0.4 : 0.5))
            {
                return "";
            }
            string pool = fake > 0 || other > 0 ? "tail.fake" : unknown > 0 ? "tail.unknown" : "tail.genuine";
            string text = Pick(pool);
            if (text == null || text == lastTail)
            {
                return "";
            }
            lastTail = text;
            return text;
        }

        private string Pick(string poolName)
        {
            if (string.IsNullOrWhiteSpace(poolName))
            {
                return null;
            }
            if (!TextLibrary.TryGet(poolName, out IReadOnlyList<string> texts) || texts == null || texts.Count == 0)
            {
                if (missingLogged.Add(poolName))
                {
                    ModEntry.LogError("DialogueComposer missing pool '" + poolName + "'; using fallback");
                }
                return null;
            }
            return texts[random.Next(texts.Count)];
        }

        private static string VerdictPool(Verdict verdict, string issue)
        {
            if (verdict == Verdict.Unknown && issue != null && issue.StartsWith("读取鉴定数据时出错"))
            {
                return "verdict.error";
            }
            switch (verdict)
            {
                case Verdict.Genuine: return "verdict.genuine";
                case Verdict.Fake: return "verdict.fake";
                case Verdict.OtherIssue: return "verdict.otherIssue";
                case Verdict.NotApplicable: return "verdict.notApplicable";
                default: return "verdict.unknown";
            }
        }

        private static string LeadPool(Verdict verdict, int weight)
        {
            switch (verdict)
            {
                case Verdict.Genuine: return "lead.genuine";
                case Verdict.Fake:
                case Verdict.OtherIssue: return weight >= 1 ? "lead.fake" : "lead.calm";
                case Verdict.Unknown: return "lead.unknown";
                default: return "lead.calm";
            }
        }

        private static string TailPool(Verdict verdict)
        {
            switch (verdict)
            {
                case Verdict.Genuine: return "tail.genuine";
                case Verdict.Fake:
                case Verdict.OtherIssue: return "tail.fake";
                case Verdict.Unknown: return "tail.unknown";
                default: return "tail.calm";
            }
        }

        private static string FallbackVerdict(Verdict verdict)
        {
            switch (verdict)
            {
                case Verdict.Genuine: return "鉴定为真。";
                case Verdict.Fake: return "鉴定为假。";
                case Verdict.OtherIssue: return "不是单纯的真假问题。";
                case Verdict.NotApplicable: return "不用鉴真假。";
                default: return "暂时看不出来。";
            }
        }

        private static string AppendExtraCounts(string text, int other, int unknown, int notApplicable)
        {
            if (other == 0 && unknown == 0 && notApplicable == 0)
            {
                return text;
            }
            string body = text.TrimEnd('。', '.');
            if (other > 0)
            {
                body += "，另有异常 " + other + " 件";
            }
            if (unknown > 0)
            {
                body += "，无法判断 " + unknown + " 件";
            }
            if (notApplicable > 0)
            {
                body += "，不用鉴定 " + notApplicable + " 件";
            }
            return body + "。";
        }

        private static string FactualHeader(DialogueLocation location, int genuine, int fake, int other, int unknown, int notApplicable)
        {
            string text = LocationLabel(location) + "：真 " + genuine + " 件，假 " + fake + " 件";
            if (other > 0)
            {
                text += "，另有异常 " + other + " 件";
            }
            if (unknown > 0)
            {
                text += "，无法判断 " + unknown + " 件";
            }
            if (notApplicable > 0)
            {
                text += "，不用鉴定 " + notApplicable + " 件";
            }
            return text + "。";
        }

        private static string LocationLabel(DialogueLocation location)
        {
            switch (location)
            {
                case DialogueLocation.Customer: return "客人提供的商品";
                case DialogueLocation.Desk: return "你的桌面";
                default: return "你手上拿的这个";
            }
        }

        private static string Fill(string text, Dictionary<string, string> values)
        {
            if (text == null || values == null)
            {
                return text;
            }
            foreach (KeyValuePair<string, string> pair in values)
            {
                text = text.Replace("{" + pair.Key + "}", pair.Value ?? "");
            }
            return text;
        }

        // One random line from a named pool, for state lines that are not part of a report.
        internal static string PickLine(string poolName)
        {
            return new DialogueComposer().Pick(poolName);
        }

    }
}
