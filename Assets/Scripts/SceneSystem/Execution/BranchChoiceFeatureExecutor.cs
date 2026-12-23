using System.Collections;
using UnityEngine;

namespace VisualNovelTool.Runtime.Scenes.Execution
{
    /// <summary>
    /// 分支选择功能执行器。
    /// 用途：在运行时显示分支选项并等待玩家选择，然后跳转到对应场景。
    /// 约束：分支选择进入后应立即展示选项；P1 新增“选项已展开”的细粒度恢复点。
    /// </summary>
    public sealed class BranchChoiceFeatureExecutor : ISceneFeatureExecutor
    {
        // 分支恢复令牌。
        // 用途：表示当前存档已经来到“分支选项待选择”阶段，读档后应直接展示选项。
        private const string AwaitingSelectionResumeToken = "branch.awaitingSelection";

        public string FeatureId => "BranchChoice";

        public FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Interaction;

        public IEnumerator Execute(SceneFeatureConfig config, SceneExecutionContext context)
        {
            // 解析分支参数；后续按钮文案、目标场景和条件表达式都从这里读取。
            BranchChoiceParameters parameters = config.GetParameters<BranchChoiceParameters>();
            if (!parameters.IsValid())
            {
                Debug.LogWarning($"场景 {context.SceneConfig.sceneId} 的分支选择配置无效。");
                yield break;
            }

            if (!string.Equals(context.ResumeToken, AwaitingSelectionResumeToken, System.StringComparison.OrdinalIgnoreCase))
            {
                // 分支选项属于当前步骤内的即时交互，不再额外消耗一次推进输入；
                // 这里只在选项真正显示前记录“已展开待选择”检查点，便于读档后直接恢复到分支界面。
                context.SaveExecutionCheckpoint(AwaitingSelectionResumeToken);
            }

            yield return ShowBranchAndWait(parameters, context);
        }

        /// <summary>
        /// 显示分支选项并等待玩家作出选择。
        /// 影响：一旦选中有效分支，会立即切换到目标场景。
        /// </summary>
        private IEnumerator ShowBranchAndWait(BranchChoiceParameters parameters, SceneExecutionContext context)
        {
            int selectedIndex = -1;

            // 运行时播放面板负责创建分支按钮，执行器只等待回调写回结果。
            yield return context.WaitForBranchSelection(
                parameters.options,
                index => selectedIndex = index);

            while (selectedIndex == -1)
            {
                yield return null;
            }

            if (selectedIndex < 0 || selectedIndex >= parameters.options.Length)
            {
                Debug.LogWarning("玩家选择了无效的分支索引。");
                yield break;
            }

            BranchOption selectedOption = parameters.options[selectedIndex];
            if (!string.IsNullOrEmpty(selectedOption.conditionExpression))
            {
                bool conditionMet = EvaluateCondition(selectedOption.conditionExpression, context);
                if (!conditionMet)
                {
                    Debug.LogWarning($"分支条件未满足：{selectedOption.conditionExpression}");
                    yield break;
                }
            }

            context.JumpToScene(selectedOption.targetSceneId);
        }

        /// <summary>
        /// 求值条件表达式。
        /// 用途：统一通过运行时状态容器判断当前分支是否可进入。
        /// </summary>
        private bool EvaluateCondition(string expression, SceneExecutionContext context)
        {
            if (!RuntimeConditionEvaluator.TryEvaluate(expression, context.StoryState, out bool result, out string errorMessage))
            {
                context.ShowStatusMessage(errorMessage, true);
                Debug.LogWarning($"[分支条件] 求值失败：{errorMessage}");
                return false;
            }

            return result;
        }
    }
}
