using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace VisualNovelTool.Runtime.ResourceManagement.UI
{
    /// <summary>
    /// 资源库界面共享工具。
    /// 用途：统一资源库主界面和资源选择弹层的节点查找、文案格式化与视觉辅助逻辑，减少重复实现。
    /// 约束：这里只处理纯 UI 辅助，不直接读写项目数据，也不驱动具体业务流程。
    /// 影响：资源库两套界面的按钮标题、类型标签、引用摘要和候选节点查找行为保持一致，后续调整时只需改一处。
    /// </summary>
    internal static class ResourceUiUtility
    {
        /// <summary>
        /// 用途：统一判断资源条目是否命中关键字搜索，避免主界面和弹层各自维护一套筛选规则。
        /// 约束：同时匹配文件名和 storedPath，空关键字默认视为命中。
        /// 影响：搜索体验在资源库主界面和选择弹层中保持一致。
        /// </summary>
        public static bool MatchesKeyword(ResourceEntry entry, string keyword)
        {
            if (entry == null)
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(keyword))
            {
                return true;
            }

            return entry.fileName.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0
                   || entry.storedPath.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// 用途：从引用统计表中取出当前资源的引用次数，供列表和详情区复用。
        /// 约束：未找到时按 0 处理，避免界面逻辑为 null 做额外分支。
        /// 影响：资源卡片和详情区显示的引用数保持同一套来源。
        /// </summary>
        public static int GetReferenceCount(
            IDictionary<string, ResourceReferenceInfo> referenceInfos,
            string storedPath)
        {
            if (referenceInfos == null)
            {
                return 0;
            }

            return referenceInfos.TryGetValue(storedPath ?? string.Empty, out ResourceReferenceInfo info) && info != null
                ? info.totalReferenceCount
                : 0;
        }

        /// <summary>
        /// 用途：把引用统计结果整理成适合详情区直接显示的摘要文本。
        /// 约束：最多预览前三条来源，避免大段文本把详情区撑坏。
        /// 影响：主资源库和资源选择弹层的引用摘要文案风格保持一致。
        /// </summary>
        public static string BuildReferenceSummary(ResourceReferenceInfo info)
        {
            if (info == null)
            {
                return "引用统计：";
            }

            if (info.totalReferenceCount <= 0)
            {
                return "引用统计：当前资源未被已知配置引用。";
            }

            StringBuilder builder = new StringBuilder();
            builder.Append("引用统计：").Append(info.totalReferenceCount);
            int previewCount = Mathf.Min(info.referenceItems.Count, 3);
            for (int i = 0; i < previewCount; i++)
            {
                ResourceReferenceItem item = info.referenceItems[i];
                builder.Append("\n- ")
                    .Append(item.sourceType)
                    .Append(" / ")
                    .Append(string.IsNullOrWhiteSpace(item.sourceName) ? item.sourceId : item.sourceName)
                    .Append(" / ")
                    .Append(item.fieldName);
            }

            if (info.referenceItems.Count > previewCount)
            {
                builder.Append("\n…");
            }

            return builder.ToString();
        }

        /// <summary>
        /// 用途：统一资源类型中文标签，避免不同界面出现不一致的命名。
        /// 约束：只覆盖当前资源系统定义的基础类型。
        /// 影响：列表、详情和提示文案中的类型名称始终一致。
        /// </summary>
        public static string GetTypeLabel(ResourceType resourceType)
        {
            switch (resourceType)
            {
                case ResourceType.Image:
                    return "图片";
                case ResourceType.Audio:
                    return "音频";
                default:
                    return "其他";
            }
        }

        /// <summary>
        /// 用途：把文件大小转换为创作者易读的短文本。
        /// 约束：当前只显示到 MB 级别，保持详情区信息简洁。
        /// 影响：资源详情中不再散落不同格式的体积显示逻辑。
        /// </summary>
        public static string FormatFileSize(long fileSizeBytes)
        {
            if (fileSizeBytes < 1024)
            {
                return $"{fileSizeBytes} B";
            }

            if (fileSizeBytes < 1024 * 1024)
            {
                return $"{fileSizeBytes / 1024f:0.0} KB";
            }

            return $"{fileSizeBytes / (1024f * 1024f):0.0} MB";
        }

        /// <summary>
        /// 用途：为没有缩略图的资源提供类型相关的回退底色。
        /// 约束：颜色需要稳定且区分度足够，避免主界面和弹层各自漂移。
        /// 影响：资源条目在无预览图时仍然有明确的类型视觉提示。
        /// </summary>
        public static Color GetFallbackItemColor(ResourceType resourceType)
        {
            switch (resourceType)
            {
                case ResourceType.Image:
                    return new Color(0.28f, 0.42f, 0.62f, 1f);
                case ResourceType.Audio:
                    return new Color(0.27f, 0.58f, 0.47f, 1f);
                default:
                    return new Color(0.45f, 0.36f, 0.5f, 1f);
            }
        }

        /// <summary>
        /// 用途：把资源名转换成安全的运行时节点名，便于调试和层级排查。
        /// 约束：只替换非法或不稳定字符，不改变资源本身的 storedPath。
        /// 影响：运行时克隆出的条目节点命名更稳定，便于定位问题。
        /// </summary>
        public static string SanitizeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "Resource";
            }

            StringBuilder builder = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char current = value[i];
                builder.Append(char.IsLetterOrDigit(current) ? current : '_');
            }

            return builder.ToString();
        }

        /// <summary>
        /// 用途：统一设置运行时按钮标题，避免每个面板重复处理 Text 组件。
        /// 约束：只负责按钮文案和字号，不改按钮配色与交互逻辑。
        /// 影响：资源库相关按钮的文字样式保持一致。
        /// </summary>
        public static void SetButtonLabel(Button button, string label, int fontSize = 15)
        {
            if (button == null)
            {
                return;
            }

            Text text = button.GetComponentInChildren<Text>(true);
            if (text == null)
            {
                return;
            }

            text.text = label ?? string.Empty;
            text.fontSize = fontSize;
        }

        /// <summary>
        /// 用途：从固定 UGUI 层级中强制获取必需组件。
        /// 约束：找不到节点或组件时直接抛错，便于尽早暴露场景结构破坏。
        /// 影响：资源库界面在节点缺失时会给出明确异常，而不是静默失效。
        /// </summary>
        public static T RequireChild<T>(Transform root, string path, string ownerName) where T : Component
        {
            Transform target = root.Find(path);
            if (target == null)
            {
                throw new InvalidOperationException($"未找到{ownerName}节点：{path}");
            }

            T component = target.GetComponent<T>();
            if (component == null)
            {
                throw new InvalidOperationException($"{ownerName}节点缺少组件 {typeof(T).Name}：{path}");
            }

            return component;
        }

        /// <summary>
        /// 用途：尝试获取可选节点组件，兼容历史场景里仍保留的旧节点命名。
        /// 约束：这里只做空返回，不负责自动创建节点。
        /// 影响：资源库可在兼容旧场景结构时保持较低耦合。
        /// </summary>
        public static T TryRequireChild<T>(Transform root, string path) where T : Component
        {
            Transform target = root.Find(path);
            return target != null ? target.GetComponent<T>() : null;
        }

        /// <summary>
        /// 用途：按候选路径顺序查找固定节点，优先复用最稳定的现有结构。
        /// 约束：候选路径顺序代表稳定性优先级，命中后立即返回。
        /// 影响：资源库主界面和弹层都能兼容旧模板节点名而不强制改场景。
        /// </summary>
        public static T RequireChildFromCandidates<T>(Transform root, string ownerName, params string[] candidatePaths) where T : Component
        {
            T component = TryRequireChildFromCandidates<T>(root, candidatePaths);
            if (component != null)
            {
                return component;
            }

            throw new InvalidOperationException($"未找到{ownerName}候选节点组件 {typeof(T).Name}。");
        }

        /// <summary>
        /// 用途：尝试按顺序解析多组候选路径，兼容资源库模板的历史命名差异。
        /// 约束：只返回首个命中的组件，不在这里做额外布局修复。
        /// 影响：面板代码不需要各自复制一套候选查找循环。
        /// </summary>
        public static T TryRequireChildFromCandidates<T>(Transform root, params string[] candidatePaths) where T : Component
        {
            if (candidatePaths == null)
            {
                return null;
            }

            for (int i = 0; i < candidatePaths.Length; i++)
            {
                T component = TryRequireChild<T>(root, candidatePaths[i]);
                if (component != null)
                {
                    return component;
                }
            }

            return null;
        }
    }
}
