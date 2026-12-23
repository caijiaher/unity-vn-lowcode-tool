using UnityEngine;
using VisualNovelTool.Runtime.Scenes.UI;

namespace VisualNovelTool.Runtime.Scenes.Execution
{
    /// <summary>
    /// 场景运行时执行器。
    /// 用途：作为运行时入口，驱动场景功能系统和场景调用链。
    /// 约束：只负责注册执行器和启动执行，不直接承载具体功能逻辑。
    /// </summary>
    public sealed class SceneRuntimeExecutor : MonoBehaviour
    {
        /// <summary>
        /// 用途：统一调度所有已注册的场景功能执行器。
        /// 影响：为空时无法启动场景播放流程。
        /// </summary>
        private SceneFeatureExecutorManager executorManager;

        /// <summary>
        /// 用途：引用同物体上的运行时播放面板，负责实际 UI 呈现。
        /// 约束：预览前应保证该组件已挂载。
        /// </summary>
        private SceneRuntimePlayerPanel runtimePlayerPanel;

        /// <summary>
        /// 用途：缓存当前正在运行的场景执行协程，便于 Esc 退出或重新预览时及时终止旧会话。
        /// 影响：若不主动停止旧协程，旧分支 UI、旧 BGM 和旧场景流程可能在退出后继续残留。
        /// </summary>
        private Coroutine activeExecutionCoroutine;

        private void Awake()
        {
            // 执行管理器只负责调度，具体功能行为由各执行器自行实现。
            executorManager = new SceneFeatureExecutorManager();
            runtimePlayerPanel = GetComponent<SceneRuntimePlayerPanel>();
            RegisterBuiltInExecutors();
        }

        /// <summary>
        /// 注册所有内置功能执行器。
        /// 约束：新增内置功能后必须同步在这里注册，否则运行时无法识别。
        /// </summary>
        private void RegisterBuiltInExecutors()
        {
            executorManager.Register(new DialogueFeatureExecutor());
            executorManager.Register(new BackgroundFeatureExecutor());
            executorManager.Register(new PortraitFeatureExecutor());
            executorManager.Register(new BgmFeatureExecutor());
            executorManager.Register(new BranchChoiceFeatureExecutor());
            executorManager.Register(new CornerPortraitFeatureExecutor());
            executorManager.Register(new SceneJumpFeatureExecutor());
            executorManager.Register(new CallSceneFeatureExecutor());
            executorManager.Register(new EndGameFeatureExecutor());
        }

        /// <summary>
        /// 执行指定场景的全部功能。
        /// 影响：会先切入运行时播放态，再启动场景执行协程。
        /// </summary>
        public void ExecuteScene(SceneConfig sceneConfig, string projectRootPath)
        {
            ExecuteScene(sceneConfig, projectRootPath, null);
        }

        /// <summary>
        /// 用途：执行指定场景并接收额外会话参数，供“开始游戏/读取游戏”接通自动存档与继续游戏链路。
        /// 约束：这里只负责切入运行时播放态和启动协程，不直接承载具体存档逻辑。
        /// </summary>
        public void ExecuteScene(SceneConfig sceneConfig, string projectRootPath, SceneExecutionSessionOptions sessionOptions)
        {
            if (executorManager == null)
            {
                Debug.LogError("场景执行器管理器尚未初始化。");
                return;
            }

            // 新会话启动前先停掉旧协程，避免旧预览在后台继续写 UI 或重新播放 BGM。
            StopCurrentExecution();

            // 每次开始执行场景前先切到真实播放态，确保后续执行器写入的是运行时 UI。
            runtimePlayerPanel?.BeginPlayback(sceneConfig, ResolveExitDestination(sessionOptions));
            activeExecutionCoroutine = StartCoroutine(RunSceneExecution(sceneConfig, projectRootPath, sessionOptions));
        }

        /// <summary>
        /// 用途：统一包裹场景执行协程，在会话自然结束时清理当前协程句柄。
        /// </summary>
        private System.Collections.IEnumerator RunSceneExecution(
            SceneConfig sceneConfig,
            string projectRootPath,
            SceneExecutionSessionOptions sessionOptions)
        {
            yield return executorManager.ExecuteScene(sceneConfig, projectRootPath, this, sessionOptions);
            activeExecutionCoroutine = null;
        }

        /// <summary>
        /// 用途：强制终止当前运行时场景执行协程，供 Esc 退出和重新启动预览时复用。
        /// 约束：这里只停止执行链，不直接处理 UI 清理，避免和播放器面板职责交叉。
        /// </summary>
        public void StopCurrentExecution()
        {
            if (activeExecutionCoroutine == null)
            {
                return;
            }

            StopCoroutine(activeExecutionCoroutine);
            activeExecutionCoroutine = null;
        }

        /// <summary>
        /// 用途：统一解析当前会话的退出目标，未显式指定时默认返回项目工作区。
        /// </summary>
        private static RuntimeExitDestination ResolveExitDestination(SceneExecutionSessionOptions sessionOptions)
        {
            return sessionOptions != null
                ? sessionOptions.exitDestination
                : RuntimeExitDestination.ProjectWorkspace;
        }

        private void OnDestroy()
        {
            StopCurrentExecution();
            executorManager = null;
        }
    }

    #region 基础功能执行器

    /// <summary>
    /// 对白功能执行器。
    /// 用途：显示当前场景配置中的对白内容。
    /// 约束：对白执行器本身只负责刷新运行时 UI；进入下一个功能的点击等待由调度层统一控制。
    /// </summary>
    public sealed class DialogueFeatureExecutor : ISceneFeatureExecutor
    {
        public string FeatureId => "Dialogue";

        public FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Display;

        public System.Collections.IEnumerator Execute(SceneFeatureConfig config, SceneExecutionContext context)
        {
            // 对白步骤本身只刷新显示结果，功能间的推进节奏交给执行管理器统一收口。
            context.ShowDialogue(context.SceneConfig.dialogueSpeakerName, context.SceneConfig.dialogueContent);
            context.ResetAdvanceState();
            context.ShowStatusMessage("正在预览场景内容，按 Esc 返回编辑。");
            yield return null;
        }
    }

    /// <summary>
    /// 背景功能执行器。
    /// 用途：切换当前场景使用的背景图。
    /// </summary>
    public sealed class BackgroundFeatureExecutor : ISceneFeatureExecutor
    {
        public string FeatureId => "Background";

        public FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Preparation;

        public System.Collections.IEnumerator Execute(SceneFeatureConfig config, SceneExecutionContext context)
        {
            context.ShowBackground(context.SceneConfig.backgroundAssetPath);
            yield return null;
        }
    }

    /// <summary>
    /// 立绘功能执行器。
    /// 用途：显示当前场景配置中的主立绘。
    /// </summary>
    public sealed class PortraitFeatureExecutor : ISceneFeatureExecutor
    {
        public string FeatureId => "Portrait";

        public FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Display;

        public System.Collections.IEnumerator Execute(SceneFeatureConfig config, SceneExecutionContext context)
        {
            context.ShowPortrait(context.SceneConfig.portraitAssetPath);
            yield return null;
        }
    }

    /// <summary>
    /// BGM 功能执行器。
    /// 用途：切换并播放当前场景的背景音乐。
    /// </summary>
    public sealed class BgmFeatureExecutor : ISceneFeatureExecutor
    {
        public string FeatureId => "Bgm";

        public FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Preparation;

        public System.Collections.IEnumerator Execute(SceneFeatureConfig config, SceneExecutionContext context)
        {
            yield return context.PlayBgm(context.SceneConfig.bgmAssetPath);
        }
    }

    /// <summary>
    /// 切换场景功能执行器。
    /// 用途：请求终止当前场景，并把执行权切换到目标场景。
    /// 约束：该功能属于场景相关推进节点，需要玩家确认后才执行。
    /// </summary>
    public sealed class SceneJumpFeatureExecutor : ISceneFeatureExecutor
    {
        public string FeatureId => "SceneJump";

        public FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Transition;

        public System.Collections.IEnumerator Execute(SceneFeatureConfig config, SceneExecutionContext context)
        {
            SceneJumpParameters parameters = config.GetParameters<SceneJumpParameters>();
            if (!parameters.IsValid())
            {
                Debug.LogWarning($"场景 {context.SceneConfig.sceneId} 的切换场景配置无效。");
                yield break;
            }

            // 切换场景会终止当前场景后续执行，先等待玩家确认推进，避免转场被瞬时跳过。
            yield return context.WaitForAdvance("点击任意位置、空格或回车后切换到下一场景，按 Esc 返回编辑。");

            context.JumpToScene(parameters.targetSceneId);
            yield return null;
        }
    }

    /// <summary>
    /// 调用场景功能执行器。
    /// 用途：把目标场景作为子流程执行，完成后返回父场景继续执行。
    /// 约束：该功能属于场景相关推进节点，需要玩家确认后才进入子流程。
    /// </summary>
    public sealed class CallSceneFeatureExecutor : ISceneFeatureExecutor
    {
        public string FeatureId => "CallScene";

        public FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Interaction;

        public System.Collections.IEnumerator Execute(SceneFeatureConfig config, SceneExecutionContext context)
        {
            CallSceneParameters parameters = config.GetParameters<CallSceneParameters>();
            if (!parameters.IsValid())
            {
                Debug.LogWarning($"场景 {context.SceneConfig.sceneId} 的调用场景配置无效。");
                yield break;
            }

            // 调用场景会切入子流程，先等待玩家推进，再进入子场景以保持交互节奏一致。
            yield return context.WaitForAdvance("点击任意位置、空格或回车后进入调用场景，按 Esc 返回编辑。");

            context.CallScene(parameters.targetSceneId);
            yield return null;
        }
    }

    /// <summary>
    /// 结束游戏功能执行器。
    /// 用途：结束当前预览并返回主界面。
    /// </summary>
    public sealed class EndGameFeatureExecutor : ISceneFeatureExecutor
    {
        public string FeatureId => "EndGame";

        public FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Transition;

        public System.Collections.IEnumerator Execute(SceneFeatureConfig config, SceneExecutionContext context)
        {
            // 结束游戏同样属于场景流程节点，先等待玩家确认推进，再退出当前预览。
            yield return context.WaitForAdvance("点击任意位置、空格或回车后结束预览，按 Esc 返回编辑。");
            context.EndGame();
            yield return null;
        }
    }

    #endregion
}
