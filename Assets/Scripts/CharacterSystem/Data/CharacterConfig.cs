using System;
using System.Collections.Generic;

namespace VisualNovelTool.Runtime.Characters
{
    [Serializable]
    public sealed class CharacterExpressionConfig
    {
        // 表情唯一标识用于在配置面板中稳定定位同一条表情记录，后续改名时也不影响引用。
        public string expressionId;

        // 表情名称用于在角色配置界面和运行时角色表情选择中展示给创作者。
        public string expressionName;

        // 表情资源路径支持项目内相对路径和项目外绝对路径，保存时会统一做规范化。
        public string expressionAssetPath;

        public CharacterExpressionConfig Clone()
        {
            return new CharacterExpressionConfig
            {
                expressionId = expressionId,
                expressionName = expressionName,
                expressionAssetPath = expressionAssetPath
            };
        }

        public bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(expressionId)
                   && !string.IsNullOrWhiteSpace(expressionName);
        }
    }

    [Serializable]
    public sealed class CharacterConfig
    {
        // 角色唯一标识用于角色文件命名和后续剧情引用，创建后应保持稳定。
        public string characterId;

        // 角色名称用于列表展示、配置面板标题和后续对白系统展示。
        public string characterName;

        // 角色默认立绘资源路径，作为角色列表缩略图和预览入口的主要来源。
        public string portraitAssetPath;

        // 表情列表用于记录角色可切换的表情资源，顺序会保留创作者的编辑顺序。
        public List<CharacterExpressionConfig> expressions = new List<CharacterExpressionConfig>();

        // 创建时间用于后续排序和数据排查。
        public string createdAt;

        // 更新时间用于标记最近一次配置落盘时间。
        public string updatedAt;

        // 数据版本用于后续角色配置结构升级兼容。
        public string configVersion;

        public static CharacterConfig CreateNew(string characterId, string characterName)
        {
            string utcNow = DateTime.UtcNow.ToString("O");

            return new CharacterConfig
            {
                characterId = characterId?.Trim() ?? string.Empty,
                characterName = characterName?.Trim() ?? string.Empty,
                portraitAssetPath = string.Empty,
                expressions = new List<CharacterExpressionConfig>(),
                createdAt = utcNow,
                updatedAt = utcNow,
                configVersion = "1.0.0"
            };
        }

        // 深拷贝用于配置面板编辑时隔离未保存的临时态，避免直接污染列表中的原始数据。
        public CharacterConfig Clone()
        {
            CharacterConfig clone = new CharacterConfig
            {
                characterId = characterId,
                characterName = characterName,
                portraitAssetPath = portraitAssetPath,
                createdAt = createdAt,
                updatedAt = updatedAt,
                configVersion = configVersion,
                expressions = new List<CharacterExpressionConfig>()
            };

            if (expressions == null)
            {
                return clone;
            }

            for (int i = 0; i < expressions.Count; i++)
            {
                if (expressions[i] == null)
                {
                    continue;
                }

                clone.expressions.Add(expressions[i].Clone());
            }

            return clone;
        }

        public void MarkUpdated()
        {
            updatedAt = DateTime.UtcNow.ToString("O");
        }

        // 有效性校验只检查结构必填项，不强制立绘和表情必须存在，允许先建角色后补素材。
        public bool IsValid()
        {
            if (string.IsNullOrWhiteSpace(characterId) || string.IsNullOrWhiteSpace(characterName))
            {
                return false;
            }

            if (expressions == null)
            {
                expressions = new List<CharacterExpressionConfig>();
            }

            for (int i = 0; i < expressions.Count; i++)
            {
                if (expressions[i] == null || !expressions[i].IsValid())
                {
                    return false;
                }
            }

            return true;
        }

        public bool TryAddExpression(CharacterExpressionConfig expression, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (expression == null || !expression.IsValid())
            {
                errorMessage = "表情配置不完整，至少需要表情 ID 和名称。";
                return false;
            }

            expressions ??= new List<CharacterExpressionConfig>();
            if (ContainsExpressionId(expression.expressionId))
            {
                errorMessage = $"已存在同 ID 表情: {expression.expressionId}";
                return false;
            }

            expressions.Add(expression.Clone());
            return true;
        }

        public bool RemoveExpression(string expressionId)
        {
            if (expressions == null || string.IsNullOrWhiteSpace(expressionId))
            {
                return false;
            }

            for (int i = expressions.Count - 1; i >= 0; i--)
            {
                if (expressions[i] == null)
                {
                    expressions.RemoveAt(i);
                    continue;
                }

                if (string.Equals(expressions[i].expressionId, expressionId, StringComparison.OrdinalIgnoreCase))
                {
                    expressions.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        public bool ContainsExpressionId(string expressionId)
        {
            if (expressions == null || string.IsNullOrWhiteSpace(expressionId))
            {
                return false;
            }

            for (int i = 0; i < expressions.Count; i++)
            {
                CharacterExpressionConfig expression = expressions[i];
                if (expression == null)
                {
                    continue;
                }

                if (string.Equals(expression.expressionId, expressionId, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
