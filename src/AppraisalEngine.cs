using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TakamatsuPet
{
    internal enum Verdict
    {
        Genuine,
        Fake,
        OtherIssue,
        NotApplicable,
        Unknown
    }

    internal sealed class AppraisalEntry
    {
        internal GameItem Item;
        internal Verdict Verdict;
        internal string Issue;
        internal string MemePool;                       // set by the part-level inspectors
        internal bool PartLevel;                        // condition/configuration issue, not a counterfeit flag
        internal string Name => string.IsNullOrWhiteSpace(Item.name) ? Item.identifier : Item.name;
    }

    internal sealed class AppraisalSummary
    {
        internal List<AppraisalEntry> Entries = new List<AppraisalEntry>();

        internal string Header(string location)
        {
            if (Entries.Count == 0)
            {
                return location + "：目前没有需要检查的物品。";
            }
            int genuine = Entries.Count(e => e.Verdict == Verdict.Genuine);
            int fake = Entries.Count(e => e.Verdict == Verdict.Fake);
            int other = Entries.Count(e => e.Verdict == Verdict.OtherIssue);
            int unknown = Entries.Count(e => e.Verdict == Verdict.Unknown);
            int notApplicable = Entries.Count(e => e.Verdict == Verdict.NotApplicable);
            string text = $"{location}：真 {genuine} 件，假 {fake} 件";
            if (other > 0)
            {
                text += $"，另有异常 {other} 件";
            }
            if (unknown > 0)
            {
                text += $"，无法判断 {unknown} 件";
            }
            if (notApplicable > 0)
            {
                text += $"，不用鉴定 {notApplicable} 件";
            }
            return text + "。";
        }
    }

    internal static class AppraisalEngine
    {
        internal static AppraisalSummary Analyze(IEnumerable<GameItem> items)
        {
            AppraisalSummary summary = new AppraisalSummary();
            foreach (GameItem item in items.Where(i => i != null))
            {
                summary.Entries.Add(Inspect(item));
            }
            return summary;
        }

        internal static string Detail(AppraisalEntry entry)
        {
            switch (entry.Verdict)
            {
                case Verdict.Fake:
                    return $"一眼丁真，鉴定为假。{entry.Name}：{entry.Issue}";
                case Verdict.Genuine:
                    return $"鉴定为真。{entry.Name}：没发现假冒痕迹。";
                case Verdict.OtherIssue:
                    return $"不是单纯的真假问题。{entry.Name}：{entry.Issue}";
                case Verdict.Unknown:
                    return $"暂时看不出来。{entry.Name}：{entry.Issue}";
                default:
                    return $"不用鉴真假。{entry.Name}：这个物品没有对应的真伪规则。";
            }
        }

        private static AppraisalEntry Inspect(GameItem item)
        {
            AppraisalEntry entry = new AppraisalEntry { Item = item };
            try
            {
                if (item.IsTag("CIGARETTE_TAG"))
                {
                    return InspectCigarette(item);
                }
                if (item.IsTag("FOOD_STAMP_TAG"))
                {
                    return InspectStamp(item);
                }
                if (item.IsTag("INS_INJECTOR_TAG"))
                {
                    return InspectInjector(item);
                }
                if (item.IsTag("RIBWICH_TAG"))
                {
                    return InspectRibwich(item);
                }
                if (item.IsTag("HAND_TAG"))
                {
                    return InspectHand(item);
                }
                if (item.IsTag("PLASMA_CELL_TAG"))
                {
                    return InspectPlasma(item);
                }
                if (item.IsTag("LIQUID_CONTAINER_TAG"))
                {
                    return InspectWater(item);
                }
                if (item.IsTag("BERRY_TAG"))
                {
                    return InspectBerry(item);
                }
                if (item.IsTag("NAVIGATION_PROCESSING_UNIT_TAG"))
                {
                    return InspectNav(item);
                }
                entry.Verdict = item.IsTag("INSPECTABLE_TAG") ? Verdict.Unknown : Verdict.NotApplicable;
                entry.Issue = entry.Verdict == Verdict.Unknown ? "它是可检查物品，但还没有对应的识别规则。" : "它不属于需要真伪鉴定的物品。";
            }
            catch (Exception ex)
            {
                entry.Verdict = Verdict.Unknown;
                entry.Issue = "读取鉴定数据时出错，未作出真假结论。";
                Debug.LogError("[高松灯企鹅桌宠]: Appraisal failed for " + item.identifier + ": " + ex.Message);
            }
            return entry;
        }

        private static AppraisalEntry InspectCigarette(GameItem item)
        {
            string condition = GenuineCondition(item, "CATEGORY_GENUINE_CIGARETTE");
            AppraisalEntry entry = new AppraisalEntry { Item = item };
            if (condition == "genuineCigarette")
            {
                entry.Verdict = Verdict.Genuine;
                return entry;
            }
            if (condition != "counterfeitCigarette")
            {
                entry.Verdict = Verdict.Unknown;
                entry.Issue = "没有找到完整的真伪状态。";
                return entry;
            }
            entry.Verdict = Verdict.Fake;
            entry.Issue = Issues(item,
                ("CIGARETTE_LETTERING_ISSUE", "文字不对"),
                ("CIGARETTE_COLOR_ISSUE", "盒体颜色不对"),
                ("CIGARETTE_SEAL_ISSUE", "封条不对"),
                ("CIGARETTE_LOGO_ISSUE", "标志不对"),
                ("CIGARETTE_BOX_ISSUE", "盒体不对"));
            return entry;
        }

        private static AppraisalEntry InspectStamp(GameItem item)
        {
            string condition = GenuineCondition(item, "CATEGORY_GENUINE_STAMP");
            AppraisalEntry entry = new AppraisalEntry { Item = item };
            if (condition == "genuineStamp")
            {
                entry.Verdict = Verdict.Genuine;
                return entry;
            }
            if (condition != "counterfeitStamp")
            {
                entry.Verdict = Verdict.Unknown;
                entry.Issue = "没有找到完整的真伪状态。";
                return entry;
            }
            entry.Verdict = Verdict.Fake;
            entry.Issue = Issues(item,
                ("STAMP_LETTERING_ISSUE", "文字不对"),
                ("STAMP_LOGO_ISSUE", "标志不对"),
                ("STAMP_SEAL_ISSUE", "封条不对"),
                ("STAMP_AMOUNT_ISSUE", "面额不对"),
                ("STAMP_CHIP_ISSUE", "芯片不对"));
            return entry;
        }

        private static AppraisalEntry InspectInjector(GameItem item)
        {
            string condition = GenuineCondition(item, "CATEGORY_GENUINE_INJECTOR");
            AppraisalEntry entry = new AppraisalEntry { Item = item };
            if (condition == "genuineInjector")
            {
                entry.Verdict = Verdict.Genuine;
                return entry;
            }
            string issues = Issues(item,
                ("ISSUE_INDICATOR", "指示灯异常"),
                ("ISSUE_LABEL", "厂商或型号写法不对"),
                ("ISSUE_SERIAL", "序列号异常"),
                ("ISSUE_BODY", "瓶身异常"),
                ("ISSUE_COLOR", "颜色不对"));
            if (condition == "counterfeitInjector")
            {
                entry.Verdict = Verdict.Fake;
                entry.Issue = issues;
                return entry;
            }
            if (condition == "expiredInjector" || condition == "unusableInjector")
            {
                entry.Verdict = Verdict.OtherIssue;
                string state = condition == "expiredInjector" ? "已过期" : "已不可使用";
                entry.Issue = state + (issues.Length > 0 ? "；" + issues : "") + "。";
                return entry;
            }
            entry.Verdict = Verdict.Unknown;
            entry.Issue = "没有找到完整的真伪或状态数据。";
            return entry;
        }

        private static AppraisalEntry InspectRibwich(GameItem item)
        {
            AppraisalEntry entry = new AppraisalEntry { Item = item };
            if (!RibwichHelper.IsCounterfeit(item))
            {
                entry.Verdict = Verdict.Genuine;
                return entry;
            }
            entry.Verdict = Verdict.Fake;
            List<string> issues = new List<string>();
            int month = item.GetTagReadonly("RIBWICH_PRODUCTION_MONTH_TAG").GetInt();
            int year = item.GetTagReadonly("RIBWICH_PRODUCTION_YEAR_TAG").GetInt();
            if (!RibwichHelper.IsValidProductionDate(month, year))
            {
                issues.Add("生产日期不对");
            }
            if (!RibwichHelper.IsValidFacilityNumber(item.GetTagReadonly("RIBWICH_FACILITY_NUMBER_TAG").GetInt()))
            {
                issues.Add("厂号不对");
            }
            if (item.GetTagReadonly("RIBWICH_DAVRE_LOGO_TAG").GetInt() != 0)
            {
                issues.Add("Davre 标志不对");
            }
            int period = RibwichHelper.GetProductionPeriod((month, year));
            int ribwichLogo = item.GetTagReadonly("RIBWICH_RIBWICH_LOGO_TAG").GetInt();
            if ((period == 1 && ribwichLogo != -1) || (period == 2 && ribwichLogo != 0))
            {
                issues.Add("Ribwich 标志与生产时期不一致");
            }
            if (item.GetTagReadonly("RIBWICH_PRODUCTION_TAG").GetInt() == -1)
            {
                issues.Add("缺少生产信息");
            }
            if (item.GetTagReadonly("RIBWICH_FACILITY_TAG").GetInt() == -1)
            {
                issues.Add("缺少厂号信息");
            }
            if (!RibwichHelper.IsValidDeluxeEdition(item))
            {
                issues.Add("豪华版配料不一致");
            }
            entry.Issue = issues.Count > 0 ? string.Join("、", issues) + "。" : "它被规则判定为假货，但缺少更具体的问题标签。";
            return entry;
        }

        // Part-level inspectors for the goods the game inspects by configuration and condition
        // rather than by a genuine/counterfeit flag: mechanical hands, plasma cells, water,
        // berries and navigation units. Each names the part that is wrong, so the bubble can say
        // which part instead of "cannot tell".
        private static AppraisalEntry InspectHand(GameItem item)
        {
            AppraisalEntry entry = new AppraisalEntry { Item = item };
            List<string> issues = new List<string>();
            string meme = null;
            string face = item.GetTagReadonly("HAND_INTERFACE").GetString();
            string marking = item.GetTagReadonly("HAND_INTERFACE_MARKING").GetString();
            string condition = item.GetTagReadonly("HAND_CONDITION").GetString();
            string material = item.GetTagReadonly("HAND_MATERIAL").GetString();
            if (face == "UNSPECIFIED")
            {
                issues.Add("接口说不清");
                meme = "hand.issue.interface";
            }
            if (marking == "SYMBOL")
            {
                issues.Add("接口标记只有符号");
                meme = meme ?? "hand.issue.interface";
            }
            if (condition == "WEAR")
            {
                issues.Add("外壳磨损");
                meme = meme ?? "hand.issue.condition";
            }
            if (condition == "DAMAGE")
            {
                issues.Add("结构损伤");
                meme = meme ?? "hand.issue.condition";
            }
            if (material != "GOLD_PLATED" && (item.spritePath ?? "").Contains("gold"))
            {
                issues.Add("材质与外观不符");
                meme = meme ?? "hand.issue.material";
            }
            return PartVerdict(entry, issues, meme);
        }

        private static AppraisalEntry InspectPlasma(GameItem item)
        {
            AppraisalEntry entry = new AppraisalEntry { Item = item };
            List<string> issues = new List<string>();
            string meme = null;
            string wear = item.GetTagReadonly("PLASMA_CASING_CONDITION_WEAR").GetString();
            if (wear == "WEAR" || wear == "WEAR_HEAVY")
            {
                issues.Add(wear == "WEAR_HEAVY" ? "外壳磨损严重" : "外壳磨损");
                meme = "plasma.issue.wear";
            }
            if (item.GetTagReadonly("PLASMA_CASING_CONDITION_CRACK").GetString() == "CRACK")
            {
                issues.Add("外壳裂了");
                meme = meme ?? "plasma.issue.crack";
            }
            if (item.GetTagReadonly("PLASMA_CASING_CONDITION_UNCOVERED").GetString() == "UNCOVERED")
            {
                issues.Add("螺丝露着");
                meme = meme ?? "plasma.issue.uncovered";
            }
            string color = item.GetTagReadonly("PLASMA_COLOR").GetString();
            if (color == "POOR1" || color == "POOR2")
            {
                issues.Add("纯度不够");
                meme = meme ?? "plasma.issue.quality";
            }
            return PartVerdict(entry, issues, meme);
        }

        private static AppraisalEntry InspectWater(GameItem item)
        {
            AppraisalEntry entry = new AppraisalEntry { Item = item };
            ItemFeature feature = item.FindItemFeatureByCategory("CATEGORY_WATER_PURITY");
            if (feature == null || feature.isDisabled)
            {
                entry.Verdict = Verdict.NotApplicable;
                entry.Issue = "容器是空的，不用鉴纯度。";
                return entry;
            }
            int purity = feature.customIntValue1;
            string claimed = feature.fakeCondition?.identifier ?? "";
            string actual = feature.realCondition?.identifier ?? "";
            if (claimed.Length == 0) claimed = WaterName(purity);
            if (actual.Length == 0) actual = WaterName(purity);
            List<string> issues = new List<string>();
            string meme = null;
            if (claimed != actual)
            {
                entry.Verdict = Verdict.Fake;
                entry.Issue = "标的是" + claimed + "，实际是" + actual + "。";
                entry.MemePool = "water.issue.gutterAsPremium";
                return entry;
            }
            if (purity < WaterFeatureHelper.RUST_WATER_PURITY)
            {
                issues.Add("是" + actual);
                meme = "water.issue.gutterAsPremium";
            }
            else if (purity < WaterFeatureHelper.GHOST_WATER_PURITY)
            {
                issues.Add(actual + "，铁锈没滤干净");
                meme = "water.issue.rust";
            }
            return PartVerdict(entry, issues, meme);
        }

        // The game's own localized water names, so the bubble says 沟渠水/基础水 rather than invented words.
        private static string WaterName(int purity)
        {
            if (purity >= WaterFeatureHelper.PURE_WATER_PURITY) return WaterFeatureHelper.PURE_WATER_DISPLAY;
            if (purity >= WaterFeatureHelper.HIGH_QUALITY_WATER_PURITY) return WaterFeatureHelper.HIGH_QUALITY_WATER_DISPLAY;
            if (purity >= WaterFeatureHelper.BASE_WATER_PURITY) return WaterFeatureHelper.BASE_WATER_DISPLAY;
            if (purity >= WaterFeatureHelper.GHOST_WATER_PURITY) return WaterFeatureHelper.GHOSTWATER_DISPLAY;
            if (purity >= WaterFeatureHelper.RUST_WATER_PURITY) return WaterFeatureHelper.RUST_WATER_DISPLAY;
            return WaterFeatureHelper.GUTTERFLOW_WATER_DISPLAY;
        }

        private static AppraisalEntry InspectBerry(GameItem item)
        {
            AppraisalEntry entry = new AppraisalEntry { Item = item };
            int condition = item.GetTagReadonly("BERRY_CONDITION_INT").GetInt();
            List<string> issues = new List<string>();
            if (condition == -2)
            {
                issues.Add("发霉了");
            }
            else if (condition == -1)
            {
                issues.Add(item.GetTagReadonly("BERRY_VISUAL_VARIANT_INT").GetInt() == 2 ? "过熟了" : "没熟透");
            }
            else if (condition == 2)
            {
                issues.Add("果子偏小");
            }
            return PartVerdict(entry, issues, null);
        }

        private static AppraisalEntry InspectNav(GameItem item)
        {
            AppraisalEntry entry = new AppraisalEntry { Item = item };
            List<string> issues = new List<string>();
            if (!item.IsTag("NPU_OPERATIONAL_TAG"))
            {
                issues.Add("开不了机");
            }
            return PartVerdict(entry, issues, null);
        }

        private static AppraisalEntry PartVerdict(AppraisalEntry entry, List<string> issues, string meme)
        {
            if (issues.Count == 0)
            {
                entry.Verdict = Verdict.Genuine;
                return entry;
            }
            entry.Verdict = Verdict.OtherIssue;
            entry.Issue = string.Join("、", issues) + "。";
            entry.MemePool = meme;
            entry.PartLevel = true;
            return entry;
        }

        // The game's own correct-value helpers, for the goods that have one. Zero means "no rule",
        // and the bubble then simply does not suggest a price.
        internal static int CorrectValue(GameItem item)
        {
            if (item == null)
            {
                return 0;
            }
            if (item.IsTag("HAND_TAG")) return AppHandHelper.GetCorrectValue(item);
            if (item.IsTag("PLASMA_CELL_TAG")) return PlasmaHelper.GetCorrectValue(item);
            if (item.IsTag("NAVIGATION_PROCESSING_UNIT_TAG")) return AppNavHelper.GetCorrectValue(item);
            if (item.IsTag("RIBWICH_TAG")) return RibwichHelper.GetCorrectValue(item);
            return 0;
        }

        private static string GenuineCondition(GameItem item, string category)
        {
            ItemFeature feature = item.FindItemFeatureByCategory(category);
            return feature?.realCondition?.identifier ?? "";
        }

        private static string Issues(GameItem item, params (string Tag, string Label)[] possibleIssues)
        {
            List<string> found = possibleIssues.Where(p => item.IsTag(p.Tag)).Select(p => p.Label).ToList();
            return found.Count > 0 ? string.Join("、", found) + "。" : "它被标记为假货，但没有提供具体问题标签。";
        }
    }
}
