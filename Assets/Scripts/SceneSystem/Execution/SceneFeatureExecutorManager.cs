using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using VisualNovelTool.Runtime.IO;
using VisualNovelTool.Runtime.Projects;
using VisualNovelTool.Runtime.Scenes.UI;

namespace VisualNovelTool.Runtime.Scenes.Execution
{
    /// <summary>
    /// 场景功能执行器管理器。
    /// 用途：按阶段调度场景功能执行，并负责处理场景调用链、切换链和恢复检查点。
    /// </summary>
    public sealed class SceneFeatureExecutorManager
    {
        // 调用场景允许的最大深度，用于阻止循环调用把运行时拖入无限递归。
        private const int MaxCallDepth = 8;

        // 场景切换链允许的最大连续跳转次数，用于限制错误配置导致的死循环。
        private const int MaxJumpChainCount = 32;

        // 功能执行器表按 FeatureId 建索引，只有已注册功能才能被运行时识别。
        private readonly Dictionary<string, ISceneFeatureExecutor> executors =
            new Dictionary<string, ISceneFeatureExecutor>(StringComparer.OrdinalIgnoreCase);

        // 用途：统一管理项目级 latest_save.json 的读写，避免执行链里直接拼路径和落盘逻辑。
        private readonly RuntimeSaveService runtimeSaveService = new RuntimeSaveService();

        private enum SceneExecutionResultType
        {
            Continue,
            Jump,
            EndGame
        }

        private readonly struct SceneExecutionResult
        {
            public SceneExecutionResult(SceneExecutionResultType resultType, string targetSceneId)
            {
                ResultType = resultType;
                TargetSceneId = targetSceneId ?? string.Empty;
            }

            public SceneExecutionResultType ResultType { get; }

            public string TargetSceneId { get; }
        }

        /// <summary>
        /// 执行态恢复与检查点上下文。
        /// 用途：在单次运行中同时维护“初始恢复链”和“当前可落盘检查点链”，避免把两套状态散落到多个参数里。
        /// </summary>
        private sealed class SceneExecutionRuntimeState
        {
            private readonly List<RuntimeSceneCheckpointFrame> restoreFrames;
            private readonly List<RuntimeSceneCheckpointFrame> activeFrames = new List<RuntimeSceneCheckpointFrame>();

            public SceneExecutionRuntimeState(SceneExecutionSessionOptions sessionOptions)
            {
                Options = sessionOptions ?? new SceneExecutionSessionOptions();
                restoreFrames = CloneFrames(Options.initialCheckpointFrames);
            }

            // 当前会话参数用于统一访问自动存档开关、项目配置和恢复数据。
            public SceneExecutionSessionOptions Options { get; }

            /// <summary>
            /// 用途：获取指定深度对应的恢复帧；只有场景 ID 与调用深度都匹配时才允许恢复，避免读到错误链路。
            /// </summary>
            public RuntimeSceneCheckpointFrame TryGetRestoreFrame(int callDepth, string sceneId)
            {
                if (callDepth < 0 || callDepth >= restoreFrames.Count)
                {
                    return null;
                }

                RuntimeSceneCheckpointFrame frame = restoreFrames[callDepth];
                if (frame == null || !frame.IsValid())
                {
                    return null;
                }

                if (frame.callDepth != callDepth
                    || !string.Equals(frame.sceneId, sceneId?.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                return frame.Clone();
            }

            /// <summary>
            /// 用途：消费掉指定深度的恢复帧，避免同一恢复点在后续场景跳转时被重复套用。
            /// </summary>
            public void ConsumeRestoreFrame(int callDepth)
            {
                if (callDepth < 0 || callDepth >= restoreFrames.Count)
                {
                    return;
                }

                restoreFrames[callDepth] = null;
            }

            /// <summary>
            /// 用途：顶层恢复链跑完后清空剩余恢复帧，保证后续自然跳转完全走实时执行逻辑。
            /// </summary>
            public void ClearRestoreFrames()
            {
                restoreFrames.Clear();
            }

            /// <summary>
            /// 用途：更新当前活动检查点帧，并自动裁掉更深层旧帧，保证调用栈快照始终与当前执行链一致。
            /// </summary>
            public void SetActiveFrame(RuntimeSceneCheckpointFrame frame)
            {
                if (frame == null)
                {
                    return;
                }

                int callDepth = Math.Max(0, frame.callDepth);
                while (activeFrames.Count > callDepth)
                {
                    activeFrames.RemoveAt(activeFrames.Count - 1);
                }

                while (activeFrames.Count < callDepth)
                {
                    activeFrames.Add(null);
                }

                RuntimeSceneCheckpointFrame clonedFrame = frame.Clone();
                if (activeFrames.Count == callDepth)
                {
                    activeFrames.Add(clonedFrame);
                }
                else
                {
                    activeFrames[callDepth] = clonedFrame;
                }
            }

            /// <summary>
            /// 用途：在场景返回上一层后裁掉更深层检查点，避免子场景残留到父场景或新场景的自动存档里。
            /// </summary>
            public void TrimActiveFramesToDepth(int maxDepth)
            {
                int targetCount = Mathf.Max(0, maxDepth + 1);
                while (activeFrames.Count > targetCount)
                {
                    activeFrames.RemoveAt(activeFrames.Count - 1);
                }
            }

            /// <summary>
            /// 用途：获取当前活动检查点链的深拷贝，用于写入 latest_save.json。
            /// </summary>
            public IReadOnlyList<RuntimeSceneCheckpointFrame> GetActiveFramesSnapshot()
            {
                return CloneFrames(activeFrames);
            }

            private static List<RuntimeSceneCheckpointFrame> CloneFrames(IReadOnlyList<RuntimeSceneCheckpointFrame> source)
            {
                List<RuntimeSceneCheckpointFrame> clonedFrames = new List<RuntimeSceneCheckpointFrame>();
                if (source == null)
                {
                    return clonedFrames;
                }

                for (int i = 0; i < source.Count; i++)
                {
                    RuntimeSceneCheckpointFrame frame = source[i];
                    if (frame == null || !frame.IsValid())
                    {
                        continue;
                    }

                    clonedFrames.Add(frame.Clone());
                }

                clonedFrames.Sort((left, right) => left.callDepth.CompareTo(right.callDepth));
                return clonedFrames;
            }
        }

        /// <summary>
        /// 注册功能执行器。
        /// 约束：只有已注册的 FeatureId 才会被运行时识别。
        /// </summary>
        public void Register(ISceneFeatureExecutor executor)
        {
            if (executor == null)
            {
                Debug.LogWarning("尝试注册空的场景功能执行器。");
                return;
            }

            string normalizedId = SceneFeatureManager.NormalizeFeatureId(executor.FeatureId);
            if (string.IsNullOrEmpty(normalizedId))
            {
                Debug.LogWarning($"功能执行器 {executor.FeatureId} 的 FeatureId 无效。");
                return;
            }

            executors[normalizedId] = executor;
        }

        /// <summary>
        /// 执行场景。
        /// 用途：处理当前场景、调用场景和切换场景的完整运行时链路。
        /// </summary>
        public IEnumerator ExecuteScene(
            SceneConfig sceneConfig,
            string projectRootPath,
            MonoBehaviour behaviour,
            SceneExecutionSessionOptions sessionOptions = null)
        {
            if (sceneConfig == null)
            {
                Debug.LogWarning("场景配置为空，无法执行。");
                yield break;
            }

            SceneExecutionSessionOptions normalizedSessionOptions = sessionOptions ?? new SceneExecutionSessionOptions();
            SceneExecutionRuntimeState runtimeState = new SceneExecutionRuntimeState(normalizedSessionOptions);
            SceneConfig currentSceneConfig = sceneConfig;
            RuntimeStoryState storyState = new RuntimeStoryState();
            if (normalizedSessionOptions.initialStoryStateSnapshot != null)
            {
                // 读取游戏时先恢复旧变量，再由恢复检查点决定从哪个场景步骤继续。
                storyState.RestoreSnapshot(normalizedSessionOptions.initialStoryStateSnapshot);
            }

            int jumpChainCount = 0;

            while (currentSceneConfig != null)
            {
                SceneExecutionResult result = default;
                yield return ExecuteSceneInternal(
                    currentSceneConfig,
                    projectRootPath,
                    behaviour,
                    0,
                    storyState,
                    runtimeState,
                    executionResult => { result = executionResult; });

                // 初始恢复链只应生效一次；顶层场景执行返回后就立即清空，后续跳转完全按实时状态推进。
                runtimeState.ClearRestoreFrames();

                if (result.ResultType == SceneExecutionResultType.EndGame)
                {
                    yield break;
                }

                if (result.ResultType != SceneExecutionResultType.Jump)
                {
                    yield break;
                }

                jumpChainCount++;
                if (jumpChainCount > MaxJumpChainCount)
                {
                    ShowRuntimeStatus(behaviour, "Preview stopped: jump chain exceeded limit " + MaxJumpChainCount + ".", true);
                    Debug.LogError($"场景切换链超过最大次数 {MaxJumpChainCount}，已强制中断。");
                    yield break;
                }

                if (!SceneConfigQuery.TryLoadSceneConfigById(projectRootPath, result.TargetSceneId, out currentSceneConfig))
                {
                    ShowRuntimeStatus(behaviour, "Preview error: target scene not found for jump: " + result.TargetSceneId, true);
                    Debug.LogError($"无法切换到目标场景，未找到场景 ID：{result.TargetSceneId}");
                    yield break;
                }
            }
        }

        /// <summary>
        /// 递归执行单个场景。
        /// 用途：支持“调用场景”作为子流程运行，完成后返回父场景继续后续功能。
        /// </summary>
        private IEnumerator ExecuteSceneInternal(
            SceneConfig sceneConfig,
            string projectRootPath,
            MonoBehaviour behaviour,
            int callDepth,
            RuntimeStoryState storyState,
            SceneExecutionRuntimeState runtimeState,
            Action<SceneExecutionResult> onCompleted)
        {
            if (sceneConfig == null || sceneConfig.sceneFeatures == null)
            {
                Debug.LogWarning("场景配置为空，无法执行。");
                onCompleted?.Invoke(new SceneExecutionResult(SceneExecutionResultType.Continue, string.Empty));
                yield break;
            }

            if (callDepth > MaxCallDepth)
            {
                Debug.LogError($"调用场景深度超过限制 {MaxCallDepth}，场景 ID：{sceneConfig.sceneId}");
                onCompleted?.Invoke(new SceneExecutionResult(SceneExecutionResultType.Continue, string.Empty));
                yield break;
            }

            // 用途：运行时严格按功能列表当前顺序执行，不能再按 executionPhase 把背景/BGM提前。
            // 影响：创作者拖到第 3、4 位的功能，会在前两步点击推进完成后再执行。
            List<SceneFeatureConfig> sortedFeatures = BuildExecutionFeatureSequence(sceneConfig.sceneFeatures);
            RuntimeSceneCheckpointFrame restoreFrame = runtimeState.TryGetRestoreFrame(callDepth, sceneConfig.sceneId);
            bool isRestoringScene = restoreFrame != null;
            int startFeatureIndex = GetSafeFeatureIndex(restoreFrame?.featureIndex ?? 0, sortedFeatures.Count);
            string initialResumeToken = restoreFrame?.resumeToken?.Trim() ?? string.Empty;
            string pendingRestoreChildSceneId = restoreFrame?.pendingCalledSceneId?.Trim() ?? string.Empty;

            if (isRestoringScene)
            {
                // 恢复时直接沿用存档中的剧情状态，不再重复 EnterScene，避免重复累计访问次数等内建变量。
                runtimeState.ConsumeRestoreFrame(callDepth);
            }
            else
            {
                storyState?.EnterScene(sceneConfig.sceneId, callDepth);
            }

            if (sortedFeatures.Count <= 0)
            {
                runtimeState.SetActiveFrame(CreateCheckpointFrame(sceneConfig, callDepth, 0, string.Empty, string.Empty, string.Empty));
                TryWriteAutoSave(projectRootPath, sceneConfig, behaviour, storyState, runtimeState);
                runtimeState.TrimActiveFramesToDepth(callDepth - 1);
                onCompleted?.Invoke(new SceneExecutionResult(SceneExecutionResultType.Continue, string.Empty));
                yield break;
            }

            if (!string.IsNullOrWhiteSpace(pendingRestoreChildSceneId))
            {
                runtimeState.SetActiveFrame(CreateCheckpointFrame(
                    sceneConfig,
                    callDepth,
                    startFeatureIndex,
                    GetFeatureIdAtIndex(sortedFeatures, startFeatureIndex),
                    string.Empty,
                    pendingRestoreChildSceneId));

                if (!SceneConfigQuery.TryLoadSceneConfigById(projectRootPath, pendingRestoreChildSceneId, out SceneConfig restoredChildSceneConfig))
                {
                    ShowRuntimeStatus(behaviour, "Load error: pending called scene not found: " + pendingRestoreChildSceneId, true);
                    Debug.LogError($"恢复调用场景失败，未找到场景 ID：{pendingRestoreChildSceneId}");
                    runtimeState.TrimActiveFramesToDepth(callDepth - 1);
                    onCompleted?.Invoke(new SceneExecutionResult(SceneExecutionResultType.Continue, string.Empty));
                    yield break;
                }

                SceneExecutionResult restoredChildResult = default;
                yield return ExecuteSceneInternal(
                    restoredChildSceneConfig,
                    projectRootPath,
                    behaviour,
                    callDepth + 1,
                    storyState,
                    runtimeState,
                    result => restoredChildResult = result);

                if (restoredChildResult.ResultType != SceneExecutionResultType.Continue)
                {
                    runtimeState.TrimActiveFramesToDepth(callDepth - 1);
                    onCompleted?.Invoke(restoredChildResult);
                    yield break;
                }
            }

            for (int i = startFeatureIndex; i < sortedFeatures.Count; i++)
            {
                SceneFeatureConfig feature = sortedFeatures[i];
                string normalizedFeatureId = SceneFeatureManager.NormalizeFeatureId(feature.featureId);
                if (!executors.TryGetValue(normalizedFeatureId, out ISceneFeatureExecutor executor))
                {
                    Debug.LogWarning($"功能 {feature.featureId} 没有注册执行器，已跳过。");
                    continue;
                }

                // 用途：executionPhase 现在只保留为配置元数据和兼容字段，运行时不再据此重排或报顺序告警。
                // 影响：把背景、BGM 等功能放到对白后面时，不会再被当成异常配置。
                if (false && executor.ExecutionPhase != feature.executionPhase)
                {
                    Debug.LogWarning(
                        $"功能 {feature.featureId} 的执行阶段不匹配：配置为 {feature.executionPhase}，执行器为 {executor.ExecutionPhase}。");
                }

                string resumeToken = i == startFeatureIndex ? initialResumeToken : string.Empty;
                runtimeState.SetActiveFrame(CreateCheckpointFrame(
                    sceneConfig,
                    callDepth,
                    i,
                    feature.featureId,
                    resumeToken,
                    string.Empty));
                TryWriteAutoSave(projectRootPath, sceneConfig, behaviour, storyState, runtimeState);

                SceneExecutionContext context = new SceneExecutionContext(
                    sceneConfig,
                    projectRootPath,
                    behaviour,
                    callDepth,
                    storyState,
                    i,
                    feature.featureId,
                    resumeToken,
                    checkpointToken => HandleFeatureCheckpointSave(
                        sceneConfig,
                        projectRootPath,
                        behaviour,
                        storyState,
                        runtimeState,
                        callDepth,
                        i,
                        feature.featureId,
                        checkpointToken));

                yield return executor.Execute(feature, context);

                if (context.HasPendingSceneCall())
                {
                    string calledSceneId = context.PendingCalledSceneId;
                    context.ClearPendingSceneCall();

                    int resumeFeatureIndexAfterChild = Mathf.Min(i + 1, sortedFeatures.Count);
                    runtimeState.SetActiveFrame(CreateCheckpointFrame(
                        sceneConfig,
                        callDepth,
                        resumeFeatureIndexAfterChild,
                        GetFeatureIdAtIndex(sortedFeatures, resumeFeatureIndexAfterChild),
                        string.Empty,
                        calledSceneId));
                    TryWriteAutoSave(projectRootPath, sceneConfig, behaviour, storyState, runtimeState);

                    if (!SceneConfigQuery.TryLoadSceneConfigById(projectRootPath, calledSceneId, out SceneConfig calledSceneConfig))
                    {
                        ShowRuntimeStatus(behaviour, "Preview error: target scene not found for call: " + calledSceneId, true);
                        Debug.LogError($"调用场景失败，未找到场景 ID：{calledSceneId}");
                        continue;
                    }

                    SceneExecutionResult childResult = default;
                    yield return ExecuteSceneInternal(
                        calledSceneConfig,
                        projectRootPath,
                        behaviour,
                        callDepth + 1,
                        storyState,
                        runtimeState,
                        result => childResult = result);

                    // 子场景若触发切场或结束游戏，应直接向上冒泡，父场景不再继续执行。
                    if (childResult.ResultType != SceneExecutionResultType.Continue)
                    {
                        runtimeState.TrimActiveFramesToDepth(callDepth - 1);
                        onCompleted?.Invoke(childResult);
                        yield break;
                    }
                }

                if (context.HasPendingSceneJump())
                {
                    runtimeState.TrimActiveFramesToDepth(callDepth - 1);
                    onCompleted?.Invoke(new SceneExecutionResult(
                        SceneExecutionResultType.Jump,
                        context.PendingTargetSceneId));
                    yield break;
                }

                if (context.IsGameEndRequested)
                {
                    runtimeState.TrimActiveFramesToDepth(callDepth - 1);
                    onCompleted?.Invoke(new SceneExecutionResult(SceneExecutionResultType.EndGame, string.Empty));
                    yield break;
                }

                if (ShouldWaitForNextFeature(i, sortedFeatures.Count))
                {
                    // 当前功能执行完后统一等待一次推进输入，确保下一个功能不会自动连跑。
                    // 约束：只在后面确实还有功能可执行时才等待，避免最后一个功能结束后多吃一次点击。
                    yield return context.WaitForAdvance(BuildNextFeaturePrompt(sortedFeatures, i + 1));
                }
            }

            runtimeState.TrimActiveFramesToDepth(callDepth - 1);
            onCompleted?.Invoke(new SceneExecutionResult(SceneExecutionResultType.Continue, string.Empty));
        }

        /// <summary>
        /// 用途：在功能执行过程中接收细粒度检查点保存请求，例如“分支选项已展开但尚未选择”。
        /// 约束：这里只更新当前深度的检查点，不修改父层或兄弟层的调用链信息。
        /// </summary>
        private void HandleFeatureCheckpointSave(
            SceneConfig sceneConfig,
            string projectRootPath,
            MonoBehaviour behaviour,
            RuntimeStoryState storyState,
            SceneExecutionRuntimeState runtimeState,
            int callDepth,
            int featureIndex,
            string featureId,
            string resumeToken)
        {
            runtimeState.SetActiveFrame(CreateCheckpointFrame(
                sceneConfig,
                callDepth,
                featureIndex,
                featureId,
                resumeToken,
                string.Empty));
            TryWriteAutoSave(projectRootPath, sceneConfig, behaviour, storyState, runtimeState);
        }

        /// <summary>
        /// 用途：按执行阶段和阶段内顺序排序功能列表。
        /// 约束：只对临时副本排序，不修改原始 sceneFeatures 列表引用。
        /// </summary>
        private static List<SceneFeatureConfig> BuildExecutionFeatureSequence(List<SceneFeatureConfig> features)
        {
            List<SceneFeatureConfig> orderedFeatures = new List<SceneFeatureConfig>();
            if (features == null)
            {
                return orderedFeatures;
            }

            for (int i = 0; i < features.Count; i++)
            {
                if (features[i] != null)
                {
                    orderedFeatures.Add(features[i]);
                }
            }

            return orderedFeatures;
        }

        /// <summary>
        /// 用途：统一写入 latest_save.json；只要正式游玩入口开启自动存档，就把当前检查点链和剧情状态快照一起落盘。
        /// </summary>
        private void TryWriteAutoSave(
            string projectRootPath,
            SceneConfig currentSceneConfig,
            MonoBehaviour behaviour,
            RuntimeStoryState storyState,
            SceneExecutionRuntimeState runtimeState)
        {
            if (runtimeState == null || runtimeState.Options == null || !runtimeState.Options.enableAutoSave)
            {
                return;
            }

            ProjectConfig projectConfig = runtimeState.Options.projectConfig ?? ProjectLoader.CurrentProjectConfig;
            if (projectConfig == null || !projectConfig.IsValid())
            {
                const string errorMessage = "当前项目配置无效，无法写入自动存档。";
                ShowRuntimeStatus(behaviour, errorMessage, true);
                Debug.LogError(errorMessage);
                return;
            }

            RuntimeStoryStateSnapshot snapshot = storyState != null
                ? storyState.CreateSnapshot()
                : new RuntimeStoryStateSnapshot();
            if (runtimeSaveService.TryWriteLatestSave(
                    projectRootPath,
                    projectConfig,
                    currentSceneConfig,
                    snapshot,
                    runtimeState.GetActiveFramesSnapshot(),
                    out string errorMessageOnSave))
            {
                return;
            }

            ShowRuntimeStatus(behaviour, errorMessageOnSave, true);
            Debug.LogError(errorMessageOnSave);
        }

        /// <summary>
        /// 用途：创建当前功能对应的检查点帧，统一描述场景、功能索引、恢复令牌和待调用子场景。
        /// </summary>
        private static RuntimeSceneCheckpointFrame CreateCheckpointFrame(
            SceneConfig sceneConfig,
            int callDepth,
            int featureIndex,
            string featureId,
            string resumeToken,
            string pendingCalledSceneId)
        {
            return new RuntimeSceneCheckpointFrame
            {
                sceneId = sceneConfig?.sceneId?.Trim() ?? string.Empty,
                sceneName = string.IsNullOrWhiteSpace(sceneConfig?.sceneName) ? sceneConfig?.sceneId ?? string.Empty : sceneConfig.sceneName.Trim(),
                callDepth = Math.Max(0, callDepth),
                featureIndex = Math.Max(0, featureIndex),
                featureId = featureId?.Trim() ?? string.Empty,
                resumeToken = resumeToken?.Trim() ?? string.Empty,
                pendingCalledSceneId = pendingCalledSceneId?.Trim() ?? string.Empty
            };
        }

        /// <summary>
        /// 用途：在恢复或生成父场景等待子场景返回的检查点时，安全读取目标功能 ID。
        /// </summary>
        private static string GetFeatureIdAtIndex(List<SceneFeatureConfig> sortedFeatures, int featureIndex)
        {
            if (sortedFeatures == null || featureIndex < 0 || featureIndex >= sortedFeatures.Count)
            {
                return string.Empty;
            }

            return sortedFeatures[featureIndex]?.featureId?.Trim() ?? string.Empty;
        }

        /// <summary>
        /// 用途：对恢复索引做统一收口，避免坏档把功能索引带到负数或超出列表末尾。
        /// </summary>
        private static int GetSafeFeatureIndex(int featureIndex, int featureCount)
        {
            if (featureCount <= 0)
            {
                return 0;
            }

            return Mathf.Clamp(featureIndex, 0, featureCount);
        }

        /// <summary>
        /// 用途：判断当前功能执行完后，是否还存在“下一个功能”等待推进。
        /// 约束：只有后续确实还有功能时才返回 true，避免场景尾部多出无意义的点击等待。
        /// </summary>
        private static bool ShouldWaitForNextFeature(int currentFeatureIndex, int featureCount)
        {
            return featureCount > 0 && currentFeatureIndex >= 0 && currentFeatureIndex < featureCount - 1;
        }

        /// <summary>
        /// 用途：生成统一的“进入下一个功能”提示文案，让运行时状态栏明确告知下一步将要进入什么功能。
        /// </summary>
        private static string BuildNextFeaturePrompt(List<SceneFeatureConfig> sortedFeatures, int nextFeatureIndex)
        {
            string nextFeatureDisplayName = GetFeatureDisplayName(GetFeatureIdAtIndex(sortedFeatures, nextFeatureIndex));
            if (string.IsNullOrWhiteSpace(nextFeatureDisplayName))
            {
                return "点击任意位置、空格或回车后执行下一个功能，按 Esc 返回编辑。";
            }

            return $"点击任意位置、空格或回车后进入下一功能：{nextFeatureDisplayName}，按 Esc 返回编辑。";
        }

        /// <summary>
        /// 用途：把功能 ID 转成创作者可读的中文名称，避免状态栏直接暴露内部标识。
        /// </summary>
        private static string GetFeatureDisplayName(string featureId)
        {
            switch (SceneFeatureManager.NormalizeFeatureId(featureId))
            {
                case "Background":
                    return "背景";

                case "Portrait":
                    return "立绘";

                case "Dialogue":
                    return "对白";

                case "Bgm":
                    return "背景音乐";

                case "BranchChoice":
                    return "分支选择";

                case "CornerPortrait":
                    return "角落头像";

                case "SceneJump":
                    return "切换场景";

                case "CallScene":
                    return "调用场景";

                case "EndGame":
                    return "结束游戏";

                default:
                    return string.IsNullOrWhiteSpace(featureId) ? string.Empty : featureId.Trim();
            }
        }

        /// <summary>
        /// 刷新运行时状态栏提示。
        /// 用途：当恢复失败、场景跳转失败或自动存档失败时，把错误直接反馈到运行时界面。
        /// </summary>
        private static void ShowRuntimeStatus(MonoBehaviour behaviour, string message, bool isError)
        {
            if (behaviour == null)
            {
                return;
            }

            SceneRuntimePlayerPanel runtimePlayerPanel = behaviour.GetComponent<SceneRuntimePlayerPanel>();
            runtimePlayerPanel?.ShowStatusMessage(message, isError);
        }
    }
}
