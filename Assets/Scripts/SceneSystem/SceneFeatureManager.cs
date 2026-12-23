using System;
using System.Collections.Generic;
using VisualNovelTool.Runtime.Scenes.UI;

namespace VisualNovelTool.Runtime.Scenes
{
    [Serializable]
    public sealed class SceneFeatureOption
    {
        // 功能标识写入场景配置后用于运行时调度，必须保持稳定。
        public string featureId;

        // 功能显示名用于配置面板和功能列表展示。
        public string displayName;

        // 功能说明用于后续扩展提示信息，避免创作者误选。
        public string description;
    }

    public static class SceneFeatureManager
    {
        // 功能列表和功能定义统一由注册表提供，避免“显示文案”和“功能实现”分散在多个文件里。
        public static IReadOnlyList<SceneFeatureOption> GetBuiltInFeatures()
        {
            return SceneFeatureDefinitionRegistry.GetFeatureOptions();
        }

        // 对外暴露功能定义查询入口，供场景配置面板和功能列表面板复用。
        internal static bool TryGetFeatureDefinition(string featureId, out SceneFeatureDefinition definition)
        {
            return SceneFeatureDefinitionRegistry.TryGetDefinition(featureId, out definition);
        }

        // 功能标识在读写配置前统一标准化，避免大小写差异导致重复项。
        public static string NormalizeFeatureId(string featureId)
        {
            if (string.IsNullOrWhiteSpace(featureId))
            {
                return string.Empty;
            }

            string trimmedFeatureId = featureId.Trim();
            return TryGetFeatureDefinition(trimmedFeatureId, out SceneFeatureDefinition definition)
                ? definition.FeatureId
                : string.Empty;
        }

        public static string GetDisplayName(string featureId)
        {
            string normalizedFeatureId = NormalizeFeatureId(featureId);
            return TryGetFeatureDefinition(normalizedFeatureId, out SceneFeatureDefinition definition)
                ? definition.DisplayName
                : normalizedFeatureId;
        }

        public static bool TryCreateFeatureConfig(string featureId, out SceneFeatureConfig featureConfig)
        {
            featureConfig = null;
            string normalizedFeatureId = NormalizeFeatureId(featureId);
            if (string.IsNullOrWhiteSpace(normalizedFeatureId))
            {
                return false;
            }

            // 功能默认配置统一由功能定义类生成，避免执行阶段、顺序和参数初值分散在面板层硬编码。
            if (!TryGetFeatureDefinition(normalizedFeatureId, out SceneFeatureDefinition definition))
            {
                return false;
            }

            featureConfig = definition.CreateDefaultConfig();
            return featureConfig != null;
        }
    }
}
