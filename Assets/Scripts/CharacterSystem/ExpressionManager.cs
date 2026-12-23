using System;
using System.Collections.Generic;

namespace VisualNovelTool.Runtime.Characters
{
    public sealed class ExpressionManager
    {
        // 当前绑定的角色配置作为表情增删改的目标容器，配置面板保存时会直接落盘这份数据。
        private CharacterConfig targetCharacterConfig;

        // 当前选中的表情 ID 用于列表高亮、删除动作和编辑上下文定位。
        private string selectedExpressionId = string.Empty;

        // 当前编辑中的表情资源路径用于实时预览和新增/更新时回写。
        private string editingExpressionAssetPath = string.Empty;

        public string SelectedExpressionId => selectedExpressionId;

        public string EditingExpressionAssetPath => editingExpressionAssetPath;

        public void BindCharacter(CharacterConfig characterConfig)
        {
            targetCharacterConfig = characterConfig;
            if (targetCharacterConfig != null && targetCharacterConfig.expressions == null)
            {
                targetCharacterConfig.expressions = new List<CharacterExpressionConfig>();
            }

            ClearSelection();
        }

        public void UnbindCharacter()
        {
            targetCharacterConfig = null;
            ClearSelection();
        }

        public IReadOnlyList<CharacterExpressionConfig> GetExpressions()
        {
            if (targetCharacterConfig == null || targetCharacterConfig.expressions == null)
            {
                return Array.Empty<CharacterExpressionConfig>();
            }

            return targetCharacterConfig.expressions;
        }

        public bool TrySelectExpression(string expressionId, out CharacterExpressionConfig expression)
        {
            expression = null;
            int expressionIndex = FindExpressionIndexById(expressionId);
            if (expressionIndex < 0)
            {
                ClearSelection();
                return false;
            }

            CharacterExpressionConfig targetExpression = targetCharacterConfig.expressions[expressionIndex];
            if (targetExpression == null)
            {
                ClearSelection();
                return false;
            }

            selectedExpressionId = targetExpression.expressionId ?? string.Empty;
            editingExpressionAssetPath = targetExpression.expressionAssetPath ?? string.Empty;
            expression = targetExpression.Clone();
            return true;
        }

        public void ClearSelection()
        {
            selectedExpressionId = string.Empty;
            editingExpressionAssetPath = string.Empty;
        }

        public void SetEditingExpressionAssetPath(string expressionAssetPath)
        {
            editingExpressionAssetPath = expressionAssetPath?.Trim() ?? string.Empty;
        }

        // 表情新增/更新统一走同一入口，确保同 ID 只会保留一条记录并稳定维护当前选中状态。
        public bool TryAddOrUpdateExpression(
            string expressionId,
            string expressionName,
            out bool isUpdate,
            out CharacterExpressionConfig savedExpression,
            out string errorMessage)
        {
            isUpdate = false;
            savedExpression = null;
            errorMessage = string.Empty;

            if (targetCharacterConfig == null)
            {
                errorMessage = "当前未绑定角色配置，无法编辑表情。";
                return false;
            }

            targetCharacterConfig.expressions ??= new List<CharacterExpressionConfig>();

            string trimmedExpressionId = expressionId?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trimmedExpressionId))
            {
                errorMessage = "表情 ID 不能为空。";
                return false;
            }

            string trimmedExpressionName = expressionName?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trimmedExpressionName))
            {
                errorMessage = "表情名称不能为空。";
                return false;
            }

            int selectedIndex = FindExpressionIndexById(selectedExpressionId);
            int targetIndex = FindExpressionIndexById(trimmedExpressionId);

            // 当编辑中改了表情 ID 时，要阻止撞到其他已存在的 ID，避免配置落盘后出现歧义。
            if (targetIndex >= 0 && selectedIndex >= 0 && targetIndex != selectedIndex)
            {
                errorMessage = $"已存在同 ID 表情: {trimmedExpressionId}";
                return false;
            }

            CharacterExpressionConfig expression = new CharacterExpressionConfig
            {
                expressionId = trimmedExpressionId,
                expressionName = trimmedExpressionName,
                expressionAssetPath = editingExpressionAssetPath ?? string.Empty
            };

            if (selectedIndex >= 0)
            {
                targetCharacterConfig.expressions[selectedIndex] = expression;
                isUpdate = true;
            }
            else if (targetIndex >= 0)
            {
                targetCharacterConfig.expressions[targetIndex] = expression;
                isUpdate = true;
            }
            else
            {
                targetCharacterConfig.expressions.Add(expression);
                isUpdate = false;
            }

            selectedExpressionId = expression.expressionId;
            editingExpressionAssetPath = expression.expressionAssetPath ?? string.Empty;
            savedExpression = expression.Clone();
            return true;
        }

        public bool TryRemoveSelectedExpression(out string removedExpressionId, out string errorMessage)
        {
            removedExpressionId = string.Empty;
            errorMessage = string.Empty;

            if (targetCharacterConfig == null || targetCharacterConfig.expressions == null)
            {
                errorMessage = "当前未绑定角色配置，无法删除表情。";
                return false;
            }

            if (string.IsNullOrWhiteSpace(selectedExpressionId))
            {
                errorMessage = "请先选择要删除的表情。";
                return false;
            }

            int selectedIndex = FindExpressionIndexById(selectedExpressionId);
            if (selectedIndex < 0)
            {
                errorMessage = "未找到要删除的表情。";
                return false;
            }

            removedExpressionId = targetCharacterConfig.expressions[selectedIndex].expressionId;
            targetCharacterConfig.expressions.RemoveAt(selectedIndex);
            ClearSelection();
            return true;
        }

        public bool TryGetSelectedExpression(out CharacterExpressionConfig expression)
        {
            expression = null;
            int selectedIndex = FindExpressionIndexById(selectedExpressionId);
            if (selectedIndex < 0)
            {
                return false;
            }

            CharacterExpressionConfig selectedExpression = targetCharacterConfig.expressions[selectedIndex];
            if (selectedExpression == null)
            {
                return false;
            }

            expression = selectedExpression.Clone();
            return true;
        }

        private int FindExpressionIndexById(string expressionId)
        {
            if (targetCharacterConfig == null
                || targetCharacterConfig.expressions == null
                || string.IsNullOrWhiteSpace(expressionId))
            {
                return -1;
            }

            for (int i = 0; i < targetCharacterConfig.expressions.Count; i++)
            {
                CharacterExpressionConfig expression = targetCharacterConfig.expressions[i];
                if (expression == null)
                {
                    continue;
                }

                if (string.Equals(expression.expressionId, expressionId, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
