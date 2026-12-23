using System;
using System.Collections.Generic;
using VisualNovelTool.Runtime.IO;

namespace VisualNovelTool.Runtime.Scenes
{
    /// <summary>
    /// 场景配置文件记录。
    /// 用途：把场景配置对象与对应文件路径打包返回，供 UI 层展示和运行时层定位来源文件时复用。
    /// </summary>
    public sealed class SceneConfigFileRecord
    {
        // 场景配置文件路径用于列表刷新、排序保存和问题排查。
        public string sceneFilePath;

        // 场景配置对象用于运行时预览、默认入口解析和配置编辑。
        public SceneConfig sceneConfig;
    }

    /// <summary>
    /// 场景配置查询工具。
    /// 用途：统一收口项目内场景配置的扫描、按 ID 查找和默认入口解析，避免 UI 与执行层重复拼接文件遍历逻辑。
    /// </summary>
    public static class SceneConfigQuery
    {
        /// <summary>
        /// 用途：加载当前项目下全部有效场景配置及其文件路径，默认按手动排序规则输出。
        /// 约束：这里只返回可读取且 `SceneConfig.IsValid()` 通过的场景，坏文件会被静默跳过以降低界面层耦合。
        /// </summary>
        public static List<SceneConfigFileRecord> LoadValidSceneRecords(string projectRootPath, bool recursiveSearch = true)
        {
            List<SceneConfigFileRecord> records = new List<SceneConfigFileRecord>();
            string normalizedProjectRootPath = PathManager.NormalizePath(projectRootPath);
            if (string.IsNullOrWhiteSpace(normalizedProjectRootPath) || !DirectoryManager.Exists(normalizedProjectRootPath))
            {
                return records;
            }

            string sceneDirectoryPath = PathManager.GetProjectSceneConfigsDirectoryByRoot(normalizedProjectRootPath);
            if (!DirectoryManager.Exists(sceneDirectoryPath))
            {
                return records;
            }

            string[] sceneFiles = DirectoryManager.GetFiles(sceneDirectoryPath, "*.json", recursiveSearch);
            for (int i = 0; i < sceneFiles.Length; i++)
            {
                if (!FileManager.TryReadJson(sceneFiles[i], out SceneConfig sceneConfig) || sceneConfig == null || !sceneConfig.IsValid())
                {
                    continue;
                }

                records.Add(new SceneConfigFileRecord
                {
                    sceneFilePath = sceneFiles[i],
                    sceneConfig = sceneConfig
                });
            }

            records.Sort((left, right) => CompareByManualOrder(left?.sceneConfig, right?.sceneConfig));
            return records;
        }

        /// <summary>
        /// 用途：按 `sceneId` 精确查找目标场景配置，供切场景、调用场景和继续游戏恢复入口复用。
        /// </summary>
        public static bool TryLoadSceneConfigById(string projectRootPath, string sceneId, out SceneConfig sceneConfig)
        {
            sceneConfig = null;
            if (string.IsNullOrWhiteSpace(projectRootPath) || string.IsNullOrWhiteSpace(sceneId))
            {
                return false;
            }

            List<SceneConfigFileRecord> records = LoadValidSceneRecords(projectRootPath, true);
            for (int i = 0; i < records.Count; i++)
            {
                SceneConfig loadedSceneConfig = records[i]?.sceneConfig;
                if (loadedSceneConfig == null)
                {
                    continue;
                }

                if (!string.Equals(loadedSceneConfig.sceneId, sceneId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                sceneConfig = loadedSceneConfig;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 用途：解析项目默认开场场景，统一复用手动排序优先的规则，供“开始游戏”和“预览项目”保持一致。
        /// </summary>
        public static bool TryResolveStartSceneConfig(string projectRootPath, out SceneConfig startSceneConfig)
        {
            startSceneConfig = null;
            List<SceneConfigFileRecord> records = LoadValidSceneRecords(projectRootPath, true);
            if (records.Count <= 0)
            {
                return false;
            }

            startSceneConfig = records[0].sceneConfig;
            return startSceneConfig != null;
        }

        /// <summary>
        /// 用途：统一手动排序模式下的场景比较规则，保证场景列表、开始游戏入口和运行时恢复链的顺序判断一致。
        /// </summary>
        public static int CompareByManualOrder(SceneConfig left, SceneConfig right)
        {
            if (ReferenceEquals(left, right))
            {
                return 0;
            }

            if (left == null)
            {
                return 1;
            }

            if (right == null)
            {
                return -1;
            }

            int compareResult = left.sortOrder.CompareTo(right.sortOrder);
            if (compareResult != 0)
            {
                return compareResult;
            }

            compareResult = string.Compare(left.createdAt, right.createdAt, StringComparison.OrdinalIgnoreCase);
            if (compareResult != 0)
            {
                return compareResult;
            }

            return string.Compare(left.sceneName, right.sceneName, StringComparison.OrdinalIgnoreCase);
        }
    }
}
