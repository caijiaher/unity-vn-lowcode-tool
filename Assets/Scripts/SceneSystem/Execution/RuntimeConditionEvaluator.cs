using System;
using System.Globalization;

namespace VisualNovelTool.Runtime.Scenes.Execution
{
    /// <summary>
    /// 运行时条件表达式求值器。
    /// 用途：把分支条件表达式解析为对运行时剧情状态的比较结果。
    /// 约束：当前仅支持 bool/flag、int、string 三类变量比较，语法保持简单可读。
    /// </summary>
    public static class RuntimeConditionEvaluator
    {
        private static readonly string[] SupportedOperators = { ">=", "<=", "==", "!=", ">", "<" };

        /// <summary>
        /// 求值条件表达式。
        /// 用途：供分支选择等运行时逻辑安全地判断当前条件是否满足。
        /// </summary>
        public static bool TryEvaluate(string expression, RuntimeStoryState storyState, out bool result, out string errorMessage)
        {
            result = false;
            errorMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(expression))
            {
                result = true;
                return true;
            }

            if (storyState == null)
            {
                errorMessage = "运行时状态不存在，无法求值条件表达式。";
                return false;
            }

            string trimmedExpression = expression.Trim();
            string selectedOperator = FindOperator(trimmedExpression);
            if (string.IsNullOrEmpty(selectedOperator))
            {
                errorMessage = $"条件表达式缺少受支持的比较运算符：{trimmedExpression}";
                return false;
            }

            string[] parts = trimmedExpression.Split(new[] { selectedOperator }, 2, StringSplitOptions.None);
            if (parts.Length != 2)
            {
                errorMessage = $"条件表达式格式无效：{trimmedExpression}";
                return false;
            }

            string left = parts[0].Trim();
            string right = parts[1].Trim();
            int dotIndex = left.IndexOf('.');
            if (dotIndex <= 0 || dotIndex >= left.Length - 1)
            {
                errorMessage = $"条件表达式变量格式无效：{left}";
                return false;
            }

            string variableType = left.Substring(0, dotIndex).Trim().ToLowerInvariant();
            string variableKey = left.Substring(dotIndex + 1).Trim();

            switch (variableType)
            {
                case "flag":
                case "bool":
                    return TryEvaluateBool(selectedOperator, variableKey, right, storyState, out result, out errorMessage);

                case "int":
                    return TryEvaluateInt(selectedOperator, variableKey, right, storyState, out result, out errorMessage);

                case "string":
                    return TryEvaluateString(selectedOperator, variableKey, right, storyState, out result, out errorMessage);

                default:
                    errorMessage = $"条件表达式暂不支持变量类型：{variableType}";
                    return false;
            }
        }

        /// <summary>
        /// 求值布尔变量表达式。
        /// 约束：仅支持 == 和 !=，右值必须能解析为布尔值。
        /// </summary>
        private static bool TryEvaluateBool(
            string selectedOperator,
            string variableKey,
            string right,
            RuntimeStoryState storyState,
            out bool result,
            out string errorMessage)
        {
            result = false;
            errorMessage = string.Empty;

            if (selectedOperator != "==" && selectedOperator != "!=")
            {
                errorMessage = $"布尔变量只支持 == 或 != 比较：{variableKey}";
                return false;
            }

            if (!TryParseBool(right, out bool expectedValue))
            {
                errorMessage = $"布尔条件右值无效：{right}";
                return false;
            }

            bool currentValue = storyState.GetBool(variableKey);
            result = selectedOperator == "==" ? currentValue == expectedValue : currentValue != expectedValue;
            return true;
        }

        /// <summary>
        /// 求值整数变量表达式。
        /// 用途：支持访问次数、分数、好感度等数值条件。
        /// </summary>
        private static bool TryEvaluateInt(
            string selectedOperator,
            string variableKey,
            string right,
            RuntimeStoryState storyState,
            out bool result,
            out string errorMessage)
        {
            result = false;
            errorMessage = string.Empty;

            if (!int.TryParse(right, NumberStyles.Integer, CultureInfo.InvariantCulture, out int expectedValue))
            {
                errorMessage = $"整数条件右值无效：{right}";
                return false;
            }

            int currentValue = storyState.GetInt(variableKey);
            result = selectedOperator switch
            {
                "==" => currentValue == expectedValue,
                "!=" => currentValue != expectedValue,
                ">" => currentValue > expectedValue,
                ">=" => currentValue >= expectedValue,
                "<" => currentValue < expectedValue,
                "<=" => currentValue <= expectedValue,
                _ => false
            };
            return true;
        }

        /// <summary>
        /// 求值字符串变量表达式。
        /// 约束：当前仅支持 == 和 !=，用于场景 ID、角色标识等文本判断。
        /// </summary>
        private static bool TryEvaluateString(
            string selectedOperator,
            string variableKey,
            string right,
            RuntimeStoryState storyState,
            out bool result,
            out string errorMessage)
        {
            result = false;
            errorMessage = string.Empty;

            if (selectedOperator != "==" && selectedOperator != "!=")
            {
                errorMessage = $"字符串变量只支持 == 或 != 比较：{variableKey}";
                return false;
            }

            string expectedValue = Unquote(right);
            string currentValue = storyState.GetString(variableKey);
            bool equals = string.Equals(currentValue, expectedValue, StringComparison.Ordinal);
            result = selectedOperator == "==" ? equals : !equals;
            return true;
        }

        /// <summary>
        /// 识别表达式中使用的比较运算符。
        /// 用途：优先匹配双字符运算符，避免 >= 被误识别成 >。
        /// </summary>
        private static string FindOperator(string expression)
        {
            for (int i = 0; i < SupportedOperators.Length; i++)
            {
                if (expression.Contains(SupportedOperators[i], StringComparison.Ordinal))
                {
                    return SupportedOperators[i];
                }
            }

            return string.Empty;
        }

        /// <summary>
        /// 解析布尔字面量。
        /// 用途：兼容 true/false 和 1/0 两种常见输入格式。
        /// </summary>
        private static bool TryParseBool(string value, out bool parsedValue)
        {
            string normalized = Unquote(value).Trim();
            if (string.Equals(normalized, "1", StringComparison.Ordinal))
            {
                parsedValue = true;
                return true;
            }

            if (string.Equals(normalized, "0", StringComparison.Ordinal))
            {
                parsedValue = false;
                return true;
            }

            return bool.TryParse(normalized, out parsedValue);
        }

        /// <summary>
        /// 去掉字符串字面量两侧的引号。
        /// 用途：兼容 `string.xxx == \"value\"` 和 `string.xxx == value` 两种写法。
        /// </summary>
        private static string Unquote(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            string trimmed = value.Trim();
            if (trimmed.Length >= 2 &&
                ((trimmed[0] == '"' && trimmed[^1] == '"') || (trimmed[0] == '\'' && trimmed[^1] == '\'')))
            {
                return trimmed.Substring(1, trimmed.Length - 2);
            }

            return trimmed;
        }
    }
}
