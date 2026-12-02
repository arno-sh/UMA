using System.Collections.Generic;

namespace MMODemo
{
    /// <summary>
    /// UMA3 HumanMale30 / HumanFemale30 的 DNA 参数中文名。
    /// 数据来自 Assets/UMA/UMA3/DNA/ 下的资产名与作用骨骼。
    /// </summary>
    public static class DnaChineseNames
    {
        static readonly Dictionary<string, string> Map = new Dictionary<string, string>
        {
            // ---------- 体型 ----------
            { "height",          "身高（整体）" },
            { "legsSize",        "腿长/腿围" },
            { "waist",           "腰围" },
            { "belly",           "肚子" },
            { "chestSize",       "胸围" },
            { "upperWeight",     "上半身胖瘦" },
            { "lowerWeight",     "下半身胖瘦" },
            { "upperMuscle",     "上半身肌肉" },
            { "lowerMuscle",     "下半身肌肉" },
            { "shoulderWidth",   "肩宽" },
            { "armLength",       "手臂长" },
            { "armWidth",        "手臂粗" },
            { "forearmLength",   "前臂长" },
            { "forearmWidth",    "前臂粗" },
            { "handsSize",       "手大小" },
            { "gluteusSize",     "臀部大小" },
            { "legSeparation",   "两腿间距" },
            { "feetSize",        "脚大小" },
            { "feetHighHeels",   "高跟脚型" },
            { "Fitness",         "健美（体脂/肌肉）" },

            // ---------- 女性 ----------
            { "breastSize",        "胸部大小" },
            { "breastWidth",       "胸部宽度" },
            { "breastPosition",    "胸部高度" },
            { "breastOrientation", "胸部朝向" },
            { "breastCleavage",    "胸部聚拢" },

            // ---------- 面部 ----------
            { "eyeSize",           "眼睛大小" },
            { "eyeSpacing",        "两眼间距" },
            { "eyeDepth",          "眼球深浅" },
            { "eyeRotation",       "眼球转动" },
            { "EyePosition",       "眼睛位置" },
            { "EyeDilation",       "瞳孔大小（BS）" },
            { "BrowPosition",      "眉毛位置" },
            { "foreheadPosition",  "额头前后" },
            { "foreheadSize",      "额头高度" },
            { "headSize",          "头大小" },
            { "headWidth",         "头宽度" },
            { "cheekSize",         "颧骨大小" },
            { "cheekWidth",        "颧骨宽度" },
            { "cheekPosition",     "颧骨位置" },
            { "cheekPronounced",   "颧骨突出度" },
            { "lowCheekPosition",  "下脸颊位置" },
            { "lowCheekPronounced","下脸颊突出" },
            { "chinSize",          "下巴大小" },
            { "chinPosition",      "下巴前后" },
            { "chinPronounced",    "下巴突出度" },
            { "jawsSize",          "下颌角大小" },
            { "jawsPosition",      "下颌角位置" },
            { "mandibleSize",      "下颌骨宽度" },
            { "mouthSize",         "嘴巴大小" },
            { "lipsSize",          "嘴唇厚薄" },
            { "noseSize",          "鼻子大小" },
            { "noseWidth",         "鼻翼宽度" },
            { "nosePosition",      "鼻子高低" },
            { "noseCurve",         "鼻梁弧度" },
            { "noseFlatten",       "鼻梁塌陷" },
            { "noseInclination",   "鼻子倾斜角" },
            { "nosePronounced",    "鼻子突出度" },
            { "noseBroken",        "歪鼻" },
            { "earsSize",          "耳朵大小" },
            { "earsPosition",      "耳朵位置" },
            { "earsRotation",      "耳朵旋转" },
            { "earsPitch",         "耳朵俯仰" },
            { "earsYaw",           "耳朵朝向" },
            { "neckThickness",     "脖子粗细" },
        };

        /// <summary>返回 "英文（中文）"，没有对照时只返回英文。</summary>
        public static string Display(string english)
        {
            if (string.IsNullOrEmpty(english)) return english;
            return Map.TryGetValue(english, out var cn) ? $"{english}（{cn}）" : english;
        }

        /// <summary>只要中文，没有对照时返回英文。</summary>
        public static string Chinese(string english)
        {
            if (string.IsNullOrEmpty(english)) return english;
            return Map.TryGetValue(english, out var cn) ? cn : english;
        }

        /// <summary>是否是人形通用参数（用于分组显示）。</summary>
        public static bool IsFace(string english)
        {
            if (string.IsNullOrEmpty(english)) return false;
            switch (english)
            {
                case "eyeSize": case "eyeSpacing": case "eyeDepth": case "eyeRotation":
                case "EyePosition": case "EyeDilation": case "BrowPosition":
                case "foreheadPosition": case "foreheadSize": case "headSize": case "headWidth":
                case "cheekSize": case "cheekWidth": case "cheekPosition": case "cheekPronounced":
                case "lowCheekPosition": case "lowCheekPronounced":
                case "chinSize": case "chinPosition": case "chinPronounced":
                case "jawsSize": case "jawsPosition": case "mandibleSize":
                case "mouthSize": case "lipsSize":
                case "noseSize": case "noseWidth": case "nosePosition": case "noseCurve":
                case "noseFlatten": case "noseInclination": case "nosePronounced": case "noseBroken":
                case "earsSize": case "earsPosition": case "earsRotation": case "earsPitch": case "earsYaw":
                case "neckThickness":
                    return true;
                default:
                    return false;
            }
        }
    }
}
