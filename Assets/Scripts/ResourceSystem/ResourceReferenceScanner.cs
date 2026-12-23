using System;
using System.Collections.Generic;
using System.IO;
using VisualNovelTool.Runtime.Characters;
using VisualNovelTool.Runtime.IO;
using VisualNovelTool.Runtime.Scenes;

namespace VisualNovelTool.Runtime.ResourceManagement
{
    /// <summary>
    /// 资源引用扫描器。
    /// 用途：扫描当前项目已知 JSON 结构，统计资源被哪些场景、角色或功能参数引用。
    /// 约束：只按已知字段和已知参数结构提取，不做全文模糊搜索，避免误判。
    /// </summary>
    public sealed class ResourceReferenceScanner
    {
        public Dictionary<string, ResourceReferenceInfo> ScanProjectReferences(string projectRootPath)
        {
            Dictionary<string, ResourceReferenceInfo> result =
                new Dictionary<string, ResourceReferenceInfo>(StringComparer.OrdinalIgnoreCase);

            string normalizedProjectRootPath = PathManager.NormalizePath(projectRootPath);
            if (string.IsNullOrWhiteSpace(normalizedProjectRootPath))
            {
                return result;
            }

            ScanProjectConfig(normalizedProjectRootPath, result);
            ScanSceneConfigs(normalizedProjectRootPath, result);
            ScanCharacterConfigs(normalizedProjectRootPath, result);
            return result;
        }

        private static void ScanProjectConfig(string projectRootPath, IDictionary<string, ResourceReferenceInfo> result)
        {
            string projectConfigPath = PathManager.GetProjectJsonPathByRoot(projectRootPath);
            if (!FileManager.TryReadJson(projectConfigPath, out Projects.ProjectConfig projectConfig) || projectConfig == null)
            {
                return;
            }

            // 当前 ProjectConfig 暂无资源字段，保留这个入口是为了后续项目级资源配置扩展时不再改调用链。
        }

        private static void ScanSceneConfigs(string projectRootPath, IDictionary<string, ResourceReferenceInfo> result)
        {
            string sceneDirectory = PathManager.GetProjectSceneConfigsDirectoryByRoot(projectRootPath);
            string[] sceneFiles = DirectoryManager.GetFiles(sceneDirectory, "*.json", false);
            for (int i = 0; i < sceneFiles.Length; i++)
            {
                if (!FileManager.TryReadJson(sceneFiles[i], out SceneConfig sceneConfig) || sceneConfig == null)
                {
                    continue;
                }

                AddReference(result, projectRootPath, sceneConfig.backgroundAssetPath, "Scene", sceneConfig.sceneId,
                    sceneConfig.sceneName, sceneFiles[i], "backgroundAssetPath");
                AddReference(result, projectRootPath, sceneConfig.bgmAssetPath, "Scene", sceneConfig.sceneId,
                    sceneConfig.sceneName, sceneFiles[i], "bgmAssetPath");
                AddReference(result, projectRootPath, sceneConfig.portraitAssetPath, "Scene", sceneConfig.sceneId,
                    sceneConfig.sceneName, sceneFiles[i], "portraitAssetPath");
                AddReference(result, projectRootPath, sceneConfig.expressionAssetPath, "Scene", sceneConfig.sceneId,
                    sceneConfig.sceneName, sceneFiles[i], "expressionAssetPath");

                if (sceneConfig.sceneFeatures == null)
                {
                    continue;
                }

                for (int featureIndex = 0; featureIndex < sceneConfig.sceneFeatures.Count; featureIndex++)
                {
                    SceneFeatureConfig featureConfig = sceneConfig.sceneFeatures[featureIndex];
                    if (featureConfig == null)
                    {
                        continue;
                    }

                    ScanSceneFeatureParameters(projectRootPath, sceneFiles[i], sceneConfig, featureConfig, result);
                }
            }
        }

        private static void ScanCharacterConfigs(string projectRootPath, IDictionary<string, ResourceReferenceInfo> result)
        {
            string characterDirectory = PathManager.GetProjectCharacterConfigsDirectoryByRoot(projectRootPath);
            string[] characterFiles = DirectoryManager.GetFiles(characterDirectory, "*.json", false);
            for (int i = 0; i < characterFiles.Length; i++)
            {
                if (!FileManager.TryReadJson(characterFiles[i], out CharacterConfig characterConfig) || characterConfig == null)
                {
                    continue;
                }

                AddReference(result, projectRootPath, characterConfig.portraitAssetPath, "Character",
                    characterConfig.characterId, characterConfig.characterName, characterFiles[i], "portraitAssetPath");

                if (characterConfig.expressions == null)
                {
                    continue;
                }

                for (int expressionIndex = 0; expressionIndex < characterConfig.expressions.Count; expressionIndex++)
                {
                    CharacterExpressionConfig expression = characterConfig.expressions[expressionIndex];
                    if (expression == null)
                    {
                        continue;
                    }

                    AddReference(result, projectRootPath, expression.expressionAssetPath, "CharacterExpression",
                        expression.expressionId, expression.expressionName, characterFiles[i], "expressionAssetPath");
                }
            }
        }

        private static void ScanSceneFeatureParameters(
            string projectRootPath,
            string sceneFilePath,
            SceneConfig sceneConfig,
            SceneFeatureConfig featureConfig,
            IDictionary<string, ResourceReferenceInfo> result)
        {
            string normalizedFeatureId = SceneFeatureManager.NormalizeFeatureId(featureConfig.featureId);
            switch (normalizedFeatureId)
            {
                case "CornerPortrait":
                    CornerPortraitParameters cornerPortraitParameters =
                        featureConfig.GetParameters<CornerPortraitParameters>();
                    AddReference(result, projectRootPath, cornerPortraitParameters.portraitAssetPath, "SceneFeature",
                        sceneConfig.sceneId, sceneConfig.sceneName, sceneFilePath,
                        "CornerPortraitParameters.portraitAssetPath");
                    break;
            }
        }

        private static void AddReference(
            IDictionary<string, ResourceReferenceInfo> result,
            string projectRootPath,
            string storedPath,
            string sourceType,
            string sourceId,
            string sourceName,
            string sourceFilePath,
            string fieldName)
        {
            string normalizedStoredPath = NormalizeStoredPath(projectRootPath, storedPath);
            if (string.IsNullOrWhiteSpace(normalizedStoredPath))
            {
                return;
            }

            if (!result.TryGetValue(normalizedStoredPath, out ResourceReferenceInfo referenceInfo))
            {
                referenceInfo = new ResourceReferenceInfo
                {
                    storedPath = normalizedStoredPath
                };
                result[normalizedStoredPath] = referenceInfo;
            }

            referenceInfo.totalReferenceCount++;
            referenceInfo.referenceItems.Add(new ResourceReferenceItem
            {
                sourceType = GetLocalizedSourceType(sourceType),
                sourceId = sourceId ?? string.Empty,
                sourceName = sourceName ?? string.Empty,
                sourceFilePath = PathManager.NormalizePath(sourceFilePath),
                fieldName = GetLocalizedFieldName(fieldName)
            });
        }

        /// <summary>
        /// 用途：把内部统计来源类型转换成创作者可直接理解的中文文案，避免资源库里暴露英文实现细节。
        /// 约束：这里只处理当前资源统计实际会出现的来源类型，未识别值回退原始文本，便于后续扩展时及时暴露遗漏。
        /// 影响：资源库主界面和资源选择弹层中的引用统计会统一显示中文来源类型。
        /// </summary>
        private static string GetLocalizedSourceType(string sourceType)
        {
            switch (sourceType ?? string.Empty)
            {
                case "Scene":
                    return "场景";
                case "Character":
                    return "角色";
                case "CharacterExpression":
                    return "角色表情";
                case "SceneFeature":
                    return "场景功能";
                default:
                    return sourceType ?? string.Empty;
            }
        }

        /// <summary>
        /// 用途：把资源字段键名转换为中文说明，确保引用统计里显示的是“背景/立绘/背景音乐”这类业务名称。
        /// 约束：字段映射需与当前 JSON 结构保持一致；若新增资源字段，应同步补充这里的映射。
        /// 影响：删除警告和资源详情区会展示更稳定、可读的引用位置描述。
        /// </summary>
        private static string GetLocalizedFieldName(string fieldName)
        {
            switch (fieldName ?? string.Empty)
            {
                case "backgroundAssetPath":
                    return "背景";
                case "bgmAssetPath":
                    return "背景音乐";
                case "portraitAssetPath":
                    return "立绘";
                case "expressionAssetPath":
                    return "表情";
                case "CornerPortraitParameters.portraitAssetPath":
                    return "角落头像";
                default:
                    return fieldName ?? string.Empty;
            }
        }

        // 用途：把相对路径和项目内绝对路径统一折叠为 storedPath，确保引用统计能和资源扫描结果准确对齐。
        private static string NormalizeStoredPath(string projectRootPath, string storedPath)
        {
            if (string.IsNullOrWhiteSpace(storedPath))
            {
                return string.Empty;
            }

            string trimmedPath = storedPath.Trim();
            if (Path.IsPathRooted(trimmedPath))
            {
                string normalizedAbsolutePath = PathManager.NormalizePath(trimmedPath);
                return PathManager.IsPathUnderRoot(projectRootPath, normalizedAbsolutePath)
                    ? PathManager.GetRelativePath(projectRootPath, normalizedAbsolutePath)
                    : normalizedAbsolutePath;
            }

            return trimmedPath.Replace('\\', '/');
        }
    }
}
