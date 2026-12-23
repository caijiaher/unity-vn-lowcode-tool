using System;
using System.Collections.Generic;

namespace VisualNovelTool.Runtime.Scenes
{
    [Serializable]
    public sealed class TransitionOption
    {
        // 转场标识写入场景配置文件，后续运行时播放效果时以它为准。
        public string transitionId;

        // 显示名称直接用于配置面板按钮和场景详情展示。
        public string displayName;

        // 描述文本用于提示创作者该转场的大致视觉效果。
        public string description;
    }

    public static class TransitionManager
    {
        // 内置转场集中定义在这里，保证场景配置和后续运行时预览使用同一套枚举源。
        private static readonly TransitionOption[] BuiltInTransitions =
        {
            new TransitionOption
            {
                transitionId = "None",
                displayName = "无转场",
                description = "切换场景时不额外播放过渡效果。"
            },
            new TransitionOption
            {
                transitionId = "Cut",
                displayName = "直接切换",
                description = "立即切换到下一个场景，适合节奏紧凑的跳转。"
            },
            new TransitionOption
            {
                transitionId = "Fade",
                displayName = "淡入淡出",
                description = "先淡出当前画面再淡入目标画面，适合作为默认过渡。"
            },
            new TransitionOption
            {
                transitionId = "Black",
                displayName = "黑屏切换",
                description = "先进入黑屏再切到目标场景，强调章节段落切换。"
            }
        };

        private static readonly Dictionary<string, TransitionOption> TransitionLookup = CreateLookup();

        // UI 面板和后续运行时播放统一从这里取转场源数据，避免两边手写不同枚举。
        public static IReadOnlyList<TransitionOption> GetBuiltInTransitions()
        {
            return BuiltInTransitions;
        }

        // 默认转场集中定义，后续如果产品要改默认值，只需要改这里和已有配置迁移逻辑。
        public static string GetDefaultTransitionId()
        {
            return "Fade";
        }

        // 外部传入的转场标识在写配置和读配置前都要走一次标准化，避免大小写或旧值造成脏数据。
        public static string NormalizeTransitionType(string transitionType)
        {
            if (string.IsNullOrWhiteSpace(transitionType))
            {
                return GetDefaultTransitionId();
            }

            return TransitionLookup.TryGetValue(transitionType.Trim(), out TransitionOption option)
                ? option.transitionId
                : GetDefaultTransitionId();
        }

        // 显示名用于列表、详情和配置按钮文本，不直接暴露内部 transitionId 给创作者。
        public static string GetDisplayName(string transitionType)
        {
            string normalizedTransitionType = NormalizeTransitionType(transitionType);
            return TransitionLookup.TryGetValue(normalizedTransitionType, out TransitionOption option)
                ? option.displayName
                : normalizedTransitionType;
        }

        // 描述文本主要服务配置面板说明和后续预览扩展，未知值时返回兜底文案而不是抛异常。
        public static string GetDescription(string transitionType)
        {
            string normalizedTransitionType = NormalizeTransitionType(transitionType);
            return TransitionLookup.TryGetValue(normalizedTransitionType, out TransitionOption option)
                ? option.description
                : "未找到该转场的说明。";
        }

        private static Dictionary<string, TransitionOption> CreateLookup()
        {
            Dictionary<string, TransitionOption> lookup = new Dictionary<string, TransitionOption>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < BuiltInTransitions.Length; i++)
            {
                lookup[BuiltInTransitions[i].transitionId] = BuiltInTransitions[i];
            }

            return lookup;
        }
    }
}
