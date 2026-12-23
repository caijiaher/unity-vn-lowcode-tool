using System;
using System.Collections;
using UnityEngine;
using VisualNovelTool.Runtime.Scenes.UI;

namespace VisualNovelTool.Runtime.Scenes.Execution
{
    /// <summary>
    /// 场景功能执行器接口。
    /// 用途：定义单个功能如何在运行时执行，保持配置层与执行层解耦。
    /// </summary>
    public interface ISceneFeatureExecutor
    {
        /// <summary>
        /// 功能唯一标识。
        /// 约束：必须与功能定义注册表中的 FeatureId 完全对应。
        /// </summary>
        string FeatureId { get; }

        /// <summary>
        /// 功能执行阶段。
        /// 约束：必须与 SceneFeatureConfig.executionPhase 保持一致。
        /// </summary>
        FeatureExecutionPhase ExecutionPhase { get; }

        /// <summary>
        /// 执行功能逻辑。
        /// 影响：执行器可通过上下文发起切场、调用子场景、结束游戏等运行时命令。
        /// </summary>
        IEnumerator Execute(SceneFeatureConfig config, SceneExecutionContext context);
    }

    /// <summary>
    /// 场景执行上下文。
    /// 用途：向功能执行器提供当前场景、项目路径和运行时命令入口。
    /// </summary>
    public sealed class SceneExecutionContext
    {
        /// <summary>
        /// 当前场景配置。
        /// </summary>
        public SceneConfig SceneConfig { get; }

        /// <summary>
        /// 当前项目根目录。
        /// 用途：供执行器解析并读取项目内的场景或资源配置。
        /// </summary>
        public string ProjectRootPath { get; }

        /// <summary>
        /// 当前调用深度。
        /// 用途：帮助调试调用场景链路，并限制递归深度。
        /// </summary>
        public int CallDepth { get; }

        /// <summary>
        /// 运行时剧情状态。
        /// 用途：承载变量、访问记录和条件表达式所需的统一会话状态。
        /// </summary>
        public RuntimeStoryState StoryState { get; }

        /// <summary>
        /// 当前功能索引。
        /// 用途：供执行器在需要细粒度恢复时标识自己所在的场景步骤。
        /// </summary>
        public int CurrentFeatureIndex { get; }

        /// <summary>
        /// 当前功能 ID。
        /// 用途：供检查点日志和细粒度恢复点描述使用。
        /// </summary>
        public string CurrentFeatureId { get; }

        /// <summary>
        /// 当前恢复令牌。
        /// 用途：描述功能内部的细粒度恢复点，例如“分支选项已展开”。
        /// </summary>
        public string ResumeToken { get; }

        /// <summary>
        /// 运行时入口脚本实例。
        /// </summary>
        private readonly MonoBehaviour behaviour;

        /// <summary>
        /// 运行时播放器面板。
        /// 用途：承接真实 UGUI 演出，避免执行器直接操作场景节点。
        /// </summary>
        private readonly SceneRuntimePlayerPanel runtimePlayerPanel;

        /// <summary>
        /// 检查点保存回调。
        /// 用途：允许功能执行器在功能内部主动请求写入细粒度恢复点。
        /// </summary>
        private readonly Action<string> saveCheckpointAction;

        /// <summary>
        /// 待跳转目标场景 ID。
        /// 影响：一旦设置，当前场景后续功能会被终止。
        /// </summary>
        public string PendingTargetSceneId { get; private set; } = string.Empty;

        /// <summary>
        /// 待调用目标场景 ID。
        /// 影响：调用场景执行完成后，当前场景会继续执行下一条功能。
        /// </summary>
        public string PendingCalledSceneId { get; private set; } = string.Empty;

        /// <summary>
        /// 是否已请求结束游戏。
        /// </summary>
        public bool IsGameEndRequested { get; private set; }

        /// <summary>
        /// 是否应停止当前场景后续功能执行。
        /// 用途：用于切换场景和结束游戏这种终止性指令。
        /// </summary>
        public bool ShouldStopCurrentSceneExecution { get; private set; }

        public SceneExecutionContext(
            SceneConfig sceneConfig,
            string projectRootPath,
            MonoBehaviour behaviour,
            int callDepth,
            RuntimeStoryState storyState,
            int currentFeatureIndex,
            string currentFeatureId,
            string resumeToken,
            Action<string> saveCheckpointAction)
        {
            SceneConfig = sceneConfig;
            ProjectRootPath = projectRootPath;
            this.behaviour = behaviour;
            CallDepth = callDepth;
            StoryState = storyState ?? new RuntimeStoryState();
            CurrentFeatureIndex = Mathf.Max(0, currentFeatureIndex);
            CurrentFeatureId = currentFeatureId?.Trim() ?? string.Empty;
            ResumeToken = resumeToken?.Trim() ?? string.Empty;
            runtimePlayerPanel = behaviour != null ? behaviour.GetComponent<SceneRuntimePlayerPanel>() : null;
            this.saveCheckpointAction = saveCheckpointAction;
        }

        /// <summary>
        /// 设置布尔变量。
        /// 用途：供后续剧情功能把运行时标志位写入统一状态容器。
        /// </summary>
        public void SetBoolVariable(string key, bool value)
        {
            StoryState.SetBool(key, value);
        }

        /// <summary>
        /// 设置整数变量。
        /// 用途：供后续剧情功能写入计数器和数值状态。
        /// </summary>
        public void SetIntVariable(string key, int value)
        {
            StoryState.SetInt(key, value);
        }

        /// <summary>
        /// 设置字符串变量。
        /// 用途：供后续剧情功能记录文本型运行时状态。
        /// </summary>
        public void SetStringVariable(string key, string value)
        {
            StoryState.SetString(key, value);
        }

        /// <summary>
        /// 请求保存当前功能的细粒度检查点。
        /// 用途：供分支等交互型功能在功能内部把“已进入某个子步骤”的状态写入自动存档。
        /// </summary>
        public void SaveExecutionCheckpoint(string resumeToken = null)
        {
            saveCheckpointAction?.Invoke(resumeToken?.Trim() ?? string.Empty);
        }

        /// <summary>
        /// 请求跳转到目标场景。
        /// 影响：记录目标场景并中断当前场景剩余步骤。
        /// </summary>
        public void JumpToScene(string targetSceneId)
        {
            if (string.IsNullOrWhiteSpace(targetSceneId))
            {
                Debug.LogWarning("[运行时] 切换场景请求缺少目标场景 ID。");
                return;
            }

            PendingTargetSceneId = targetSceneId.Trim();
            PendingCalledSceneId = string.Empty;
            IsGameEndRequested = false;
            ShouldStopCurrentSceneExecution = true;
            Debug.Log($"[运行时] 准备切换到场景：{PendingTargetSceneId}");
        }

        /// <summary>
        /// 请求调用目标场景。
        /// 用途：把目标场景作为子流程执行，结束后继续当前场景下一条功能。
        /// </summary>
        public void CallScene(string targetSceneId)
        {
            if (string.IsNullOrWhiteSpace(targetSceneId))
            {
                Debug.LogWarning("[运行时] 调用场景请求缺少目标场景 ID。");
                return;
            }

            // 调用场景只挂起当前执行点，不应像切换场景一样终止父场景后续流程。
            PendingCalledSceneId = targetSceneId.Trim();
            Debug.Log($"[运行时] 调用子场景：{PendingCalledSceneId}，当前深度：{CallDepth}");
        }

        /// <summary>
        /// 清理待调用场景请求。
        /// 用途：执行管理器在成功进入子场景后调用，避免重复执行同一请求。
        /// </summary>
        public void ClearPendingSceneCall()
        {
            PendingCalledSceneId = string.Empty;
        }

        /// <summary>
        /// 结束当前游戏并返回主界面。
        /// 用途：复用已有项目状态清理与场景内主界面节点，保持现有结构不变。
        /// </summary>
        public void EndGame()
        {
            PendingTargetSceneId = string.Empty;
            PendingCalledSceneId = string.Empty;
            IsGameEndRequested = true;
            ShouldStopCurrentSceneExecution = true;
            runtimePlayerPanel?.EndPlayback();

            VisualNovelTool.Runtime.Projects.ProjectLoader projectLoader =
                behaviour != null ? behaviour.GetComponent<VisualNovelTool.Runtime.Projects.ProjectLoader>() : null;
            if (projectLoader != null)
            {
                projectLoader.ClearLoadedProject();
            }
            else
            {
                VisualNovelTool.Runtime.Projects.ProjectLoader.ClearLoadedProjectState();
            }

            if (behaviour != null)
            {
                Transform browserRoot = behaviour.transform.Find("ProjectBrowserRoot");
                if (browserRoot != null)
                {
                    browserRoot.gameObject.SetActive(true);
                }

                Transform workspaceRoot = behaviour.transform.Find("WorkspaceRoot");
                if (workspaceRoot != null)
                {
                    workspaceRoot.gameObject.SetActive(false);
                }
            }

            Debug.Log("[运行时] 当前游戏已结束，准备返回主界面。");
        }

        public bool HasPendingSceneJump()
        {
            return !string.IsNullOrWhiteSpace(PendingTargetSceneId);
        }

        public bool HasPendingSceneCall()
        {
            return !string.IsNullOrWhiteSpace(PendingCalledSceneId);
        }

        /// <summary>
        /// 准备进入真实播放态。
        /// 用途：在执行首个场景前切换到运行时播放器界面，隐藏当前编辑工作区。
        /// </summary>
        public void BeginPlayback()
        {
            runtimePlayerPanel?.BeginPlayback(SceneConfig);
        }

        /// <summary>
        /// 显示背景。
        /// 用途：供背景执行器使用固定 UGUI 节点承接场景背景演出。
        /// </summary>
        public void ShowBackground(string assetPath)
        {
            if (runtimePlayerPanel == null)
            {
                Debug.LogWarning($"[运行时] 缺少 SceneRuntimePlayerPanel，无法显示背景：{assetPath}");
                return;
            }

            runtimePlayerPanel.ShowBackground(assetPath, ProjectRootPath);
        }

        /// <summary>
        /// 显示主立绘。
        /// 用途：供立绘执行器更新当前场景主视觉角色。
        /// </summary>
        public void ShowPortrait(string assetPath)
        {
            if (runtimePlayerPanel == null)
            {
                Debug.LogWarning($"[运行时] 缺少 SceneRuntimePlayerPanel，无法显示主立绘：{assetPath}");
                return;
            }

            runtimePlayerPanel.ShowPortrait(assetPath, ProjectRootPath);
        }

        /// <summary>
        /// 播放场景 BGM。
        /// 用途：复用播放器上的单一 AudioSource，避免音频状态分散。
        /// </summary>
        public IEnumerator PlayBgm(string assetPath)
        {
            if (runtimePlayerPanel == null)
            {
                Debug.LogWarning($"[运行时] 缺少 SceneRuntimePlayerPanel，无法播放 BGM：{assetPath}");
                yield break;
            }

            yield return runtimePlayerPanel.PlayBgm(assetPath, ProjectRootPath);
        }

        /// <summary>
        /// 显示对白。
        /// 用途：刷新运行时对白框文本，随后由 WaitForAdvance 挂起等待玩家继续。
        /// </summary>
        public void ShowDialogue(string speakerName, string dialogueContent)
        {
            if (runtimePlayerPanel == null)
            {
                Debug.LogWarning("[运行时] 缺少 SceneRuntimePlayerPanel，无法显示对白。");
                return;
            }

            runtimePlayerPanel.ShowDialogue(speakerName, dialogueContent);
        }

        /// <summary>
        /// 清理推进输入状态。
        /// 用途：对白等即时显示型功能刷新后，主动清掉遗留输入，避免后续场景相关节点误吃点击或空格。
        /// </summary>
        public void ResetAdvanceState()
        {
            runtimePlayerPanel?.ResetAdvanceState();
        }

        /// <summary>
        /// 刷新运行时状态栏。
        /// 用途：让执行器和调度器都能把预览提示或错误直接显示到运行时界面。
        /// </summary>
        public void ShowStatusMessage(string message, bool isError = false)
        {
            runtimePlayerPanel?.ShowStatusMessage(message, isError);
        }

        /// <summary>
        /// 等待玩家执行一次推进输入。
        /// 用途：作为运行时场景步骤推进的统一入口，既可供场景相关节点使用，也可供调度层控制功能间点击推进。
        /// </summary>
        public IEnumerator WaitForAdvance(string promptMessage = null)
        {
            if (runtimePlayerPanel == null)
            {
                yield break;
            }

            if (string.IsNullOrWhiteSpace(promptMessage))
            {
                yield return runtimePlayerPanel.WaitForAdvance();
                yield break;
            }

            yield return runtimePlayerPanel.WaitForAdvance(promptMessage);
        }

        /// <summary>
        /// 显示分支选择 UI 并等待玩家选择。
        /// 约束：回调语义保持“选中即返回索引”，便于现有执行器逻辑复用。
        /// </summary>
        public IEnumerator WaitForBranchSelection(BranchOption[] options, Action<int> onSelected)
        {
            if (runtimePlayerPanel == null)
            {
                Debug.LogWarning("[运行时] 缺少 SceneRuntimePlayerPanel，无法显示分支选择。");
                onSelected?.Invoke(-1);
                yield break;
            }

            yield return runtimePlayerPanel.ShowChoices(options, onSelected);
        }

        /// <summary>
        /// 显示图片精灵。
        /// 用途：当前供角落头像等扩展元素复用，统一走运行时播放器面板。
        /// </summary>
        public void ShowSprite(string assetPath, CornerAnchor anchor, Vector2 offset, float scale)
        {
            if (runtimePlayerPanel == null)
            {
                Debug.LogWarning($"[运行时] 缺少 SceneRuntimePlayerPanel，无法显示扩展精灵：{assetPath}");
                return;
            }

            runtimePlayerPanel.ShowCornerPortrait(assetPath, ProjectRootPath, anchor, offset, scale);
        }

        /// <summary>
        /// 隐藏指定 UI 元素。
        /// 用途：统一把清理请求下发给运行时播放器，避免执行器直接碰 UI 节点。
        /// </summary>
        public void HideUIElement(UIElementType elementType)
        {
            if (runtimePlayerPanel == null)
            {
                Debug.LogWarning($"[运行时] 缺少 SceneRuntimePlayerPanel，无法隐藏 UI 元素：{elementType}");
                return;
            }

            runtimePlayerPanel.HideElement(elementType);
        }
    }

    /// <summary>
    /// UI 元素类型枚举。
    /// 用途：统一标识运行时可见元素，供不同功能共享清理入口。
    /// </summary>
    public enum UIElementType
    {
        Portrait,
        Background,
        Dialogue,
        BranchChoice,
        CornerPortrait
    }
}
