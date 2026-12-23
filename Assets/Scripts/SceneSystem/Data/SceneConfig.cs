using System;
using System.Collections.Generic;
using UnityEngine;
using VisualNovelTool.Runtime.IO;

namespace VisualNovelTool.Runtime.Scenes
{
    /// <summary>
    /// 场景功能配置，定义场景中需要执行的功能步骤及其参数。
    /// 用途：支持可扩展的功能系统，每个功能可以有自己的专属配置参数。
    /// </summary>
    [Serializable]
    public sealed class SceneFeatureConfig
    {
        // 功能标识用于运行时按顺序执行对应的场景功能步骤。
        public string featureId;

        // 功能执行阶段用于控制不同功能的执行时机（准备、显示、交互、转场）。
        public FeatureExecutionPhase executionPhase = FeatureExecutionPhase.Display;

        // 同阶段内的执行顺序，数值越小越先执行。
        public int executionOrder = 0;

        // JSON 序列化的功能参数字符串，支持各功能自定义复杂配置。
        public string parametersJson = string.Empty;

        /// <summary>
        /// 获取强类型的功能参数对象。
        /// </summary>
        /// <typeparam name="T">参数类型，必须是 SceneFeatureParametersBase 的子类</typeparam>
        /// <returns>反序列化后的参数对象，如果为空则返回默认值</returns>
        public T GetParameters<T>() where T : SceneFeatureParametersBase, new()
        {
            if (string.IsNullOrEmpty(parametersJson))
            {
                return new T();
            }

            try
            {
                return JsonHelper.FromJson<T>(parametersJson);
            }
            catch (Exception)
            {
                Debug.LogWarning($"功能 {featureId} 的参数解析失败，使用默认值。");
                return new T();
            }
        }

        /// <summary>
        /// 设置功能参数并自动序列化为 JSON 字符串。
        /// </summary>
        /// <typeparam name="T">参数类型</typeparam>
        /// <param name="parameters">要保存的参数对象</param>
        public void SetParameters<T>(T parameters) where T : SceneFeatureParametersBase
        {
            if (parameters == null)
            {
                parametersJson = string.Empty;
                return;
            }

            parametersJson = JsonHelper.ToJson(parameters);
        }

        public SceneFeatureConfig Clone()
        {
            return new SceneFeatureConfig
            {
                featureId = featureId,
                executionPhase = executionPhase,
                executionOrder = executionOrder,
                parametersJson = parametersJson
            };
        }

        public bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(featureId);
        }
    }

    /// <summary>
    /// 功能执行阶段枚举。
    /// 用途：控制不同功能在场景生命周期中的执行时机。
    /// </summary>
    public enum FeatureExecutionPhase
    {
        /// <summary>
        /// 准备阶段：加载资源、初始化状态（最先执行）。
        /// </summary>
        Preparation = 0,

        /// <summary>
        /// 显示阶段：更新画面内容（背景、立绘、对白等）。
        /// </summary>
        Display = 100,

        /// <summary>
        /// 交互阶段：等待玩家输入（分支选择、选项等）。
        /// </summary>
        Interaction = 200,

        /// <summary>
        /// 转场阶段：场景切换、跳转逻辑（最后执行）。
        /// </summary>
        Transition = 300
    }

    [Serializable]
    public sealed class SceneConfig
    {
        // 场景唯一标识用于列表引用、后续节点跳转和跨配置关联。
        public string sceneId;

        // 场景名称会直接显示在场景列表中，同时默认作为 JSON 文件名。
        public string sceneName;

        // 背景资源路径用于后续编辑器和运行时预览快速定位背景图。
        public string backgroundAssetPath;

        // BGM 资源路径用于记录该场景默认播放的背景音乐。
        public string bgmAssetPath;

        // 说话角色名称用于运行时对话框显示，允许为空（例如旁白场景）。
        public string dialogueSpeakerName;

        // 对白文本用于运行时逐场景执行时直接渲染到对话框，是“场景即对话单元”的核心内容。
        public string dialogueContent;

        // 立绘资源路径用于运行时显示当前场景角色立绘，支持项目内相对路径与项目外绝对路径。
        public string portraitAssetPath;

        // 表情资源路径用于覆盖默认立绘表情，未设置时由运行时按立绘或角色默认表情兜底。
        public string expressionAssetPath;

        // 功能执行列表用于定义该场景运行时的严格执行顺序，顺序即流程。
        public List<SceneFeatureConfig> sceneFeatures = new List<SceneFeatureConfig>();

        // 转场类型用于描述进入该场景时采用的默认视觉过渡效果。
        public string transitionType;

        // 创建时间用于列表排序和场景信息展示。
        public string createdAt;

        // 更新时间用于后续场景编辑保存时标记最新修改时间。
        public string updatedAt;

        // 数据版本用于后续兼容场景配置升级。
        public string configVersion;

        // 手动排序值用于场景列表拖拽后持久化显示顺序，数值越小越靠前。
        public int sortOrder;

        public static SceneConfig CreateNew(string sceneName)
        {
            string utcNow = DateTime.UtcNow.ToString("O");

            return new SceneConfig
            {
                sceneId = Guid.NewGuid().ToString("N"),
                sceneName = sceneName?.Trim() ?? string.Empty,
                backgroundAssetPath = string.Empty,
                bgmAssetPath = string.Empty,
                dialogueSpeakerName = string.Empty,
                dialogueContent = string.Empty,
                portraitAssetPath = string.Empty,
                expressionAssetPath = string.Empty,
                sceneFeatures = new List<SceneFeatureConfig>(),
                transitionType = TransitionManager.GetDefaultTransitionId(),
                createdAt = utcNow,
                updatedAt = utcNow,
                configVersion = "1.1.0",
                sortOrder = 0
            };
        }

        public SceneConfig Clone()
        {
            return new SceneConfig
            {
                sceneId = sceneId,
                sceneName = sceneName,
                backgroundAssetPath = backgroundAssetPath,
                bgmAssetPath = bgmAssetPath,
                dialogueSpeakerName = dialogueSpeakerName,
                dialogueContent = dialogueContent,
                portraitAssetPath = portraitAssetPath,
                expressionAssetPath = expressionAssetPath,
                sceneFeatures = CloneSceneFeatures(),
                transitionType = transitionType,
                createdAt = createdAt,
                updatedAt = updatedAt,
                configVersion = configVersion,
                sortOrder = sortOrder
            };
        }

        /// <summary>
        /// 用途：把最新保存成功的场景快照回写到当前对象，保持外部持有的 `SceneConfig` 引用继续有效。
        /// 约束：这里只同步内存字段，不负责额外写盘；调用方应先确保 `source` 已经过规范化和持久化。
        /// 影响：功能内联编辑器在保存后不会因为场景对象被整体替换而继续写回旧引用，后续输入可继续同步到当前选中的场景配置。
        /// </summary>
        public void CopyFrom(SceneConfig source)
        {
            if (source == null)
            {
                return;
            }

            sceneId = source.sceneId;
            sceneName = source.sceneName;
            backgroundAssetPath = source.backgroundAssetPath;
            bgmAssetPath = source.bgmAssetPath;
            dialogueSpeakerName = source.dialogueSpeakerName;
            dialogueContent = source.dialogueContent;
            portraitAssetPath = source.portraitAssetPath;
            expressionAssetPath = source.expressionAssetPath;
            sceneFeatures = source.CloneSceneFeatures();
            transitionType = source.transitionType;
            createdAt = source.createdAt;
            updatedAt = source.updatedAt;
            configVersion = source.configVersion;
            sortOrder = source.sortOrder;
        }

        public void MarkUpdated()
        {
            updatedAt = DateTime.UtcNow.ToString("O");
        }

        public bool IsValid()
        {
            sceneFeatures ??= new List<SceneFeatureConfig>();
            for (int i = 0; i < sceneFeatures.Count; i++)
            {
                if (sceneFeatures[i] == null || !sceneFeatures[i].IsValid())
                {
                    return false;
                }
            }

            return !string.IsNullOrWhiteSpace(sceneId)
                   && !string.IsNullOrWhiteSpace(sceneName)
                   && !string.IsNullOrWhiteSpace(transitionType);
        }

        // 功能列表深拷贝用于编辑态隔离，防止未保存修改污染列表中的原始数据。
        private List<SceneFeatureConfig> CloneSceneFeatures()
        {
            List<SceneFeatureConfig> clonedFeatures = new List<SceneFeatureConfig>();
            if (sceneFeatures == null)
            {
                return clonedFeatures;
            }

            for (int i = 0; i < sceneFeatures.Count; i++)
            {
                SceneFeatureConfig feature = sceneFeatures[i];
                if (feature == null)
                {
                    continue;
                }

                clonedFeatures.Add(feature.Clone());
            }

            return clonedFeatures;
        }
    }
}
