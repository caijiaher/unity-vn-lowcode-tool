using System;
using UnityEngine;

namespace VisualNovelTool.Runtime.Scenes
{
    /// <summary>
    /// 场景功能通用参数基类。
    /// 用途：统一所有功能参数的序列化入口，保证功能配置可被安全读写。
    /// </summary>
    [Serializable]
    public abstract class SceneFeatureParametersBase
    {
        /// <summary>
        /// 验证参数是否有效。
        /// 约束：子类必须返回能否安全进入运行时执行阶段的结果。
        /// </summary>
        public abstract bool IsValid();

        /// <summary>
        /// 深拷贝当前参数对象。
        /// 用途：供编辑态和运行时隔离修改，避免直接污染原对象引用。
        /// </summary>
        public abstract SceneFeatureParametersBase Clone();
    }

    /// <summary>
    /// 分支选择功能参数。
    /// 用途：保存选项列表、显示位置和显示时机。
    /// </summary>
    [Serializable]
    public sealed class BranchChoiceParameters : SceneFeatureParametersBase
    {
        /// <summary>
        /// 分支选项列表。
        /// 约束：至少需要一个有效选项。
        /// </summary>
        public BranchOption[] options = Array.Empty<BranchOption>();

        /// <summary>
        /// 分支 UI 的显示锚点。
        /// </summary>
        public CornerAnchor displayAnchor = CornerAnchor.Center;

        /// <summary>
        /// 是否在对白前显示分支。
        /// </summary>
        public bool showBeforeDialogue;

        public override bool IsValid()
        {
            if (options == null || options.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < options.Length; i++)
            {
                if (options[i] == null || !options[i].IsValid())
                {
                    return false;
                }
            }

            return true;
        }

        public override SceneFeatureParametersBase Clone()
        {
            BranchChoiceParameters clone = new BranchChoiceParameters
            {
                displayAnchor = displayAnchor,
                showBeforeDialogue = showBeforeDialogue,
                options = new BranchOption[options.Length]
            };

            for (int i = 0; i < options.Length; i++)
            {
                if (options[i] != null)
                {
                    clone.options[i] = options[i].Clone();
                }
            }

            return clone;
        }
    }

    /// <summary>
    /// 单个分支选项配置。
    /// 用途：描述玩家看到的文本、跳转目标和可选条件。
    /// </summary>
    [Serializable]
    public sealed class BranchOption
    {
        /// <summary>
        /// 选项显示文本。
        /// </summary>
        public string optionText;

        /// <summary>
        /// 选中后跳转到的目标场景 ID。
        /// </summary>
        public string targetSceneId;

        /// <summary>
        /// 可选条件表达式。
        /// 影响：不为空时会在运行时判断是否允许进入该选项。
        /// </summary>
        public string conditionExpression;

        public bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(optionText)
                   && !string.IsNullOrWhiteSpace(targetSceneId);
        }

        public BranchOption Clone()
        {
            return new BranchOption
            {
                optionText = optionText,
                targetSceneId = targetSceneId,
                conditionExpression = conditionExpression
            };
        }
    }

    /// <summary>
    /// 切换场景功能参数。
    /// 用途：保存需要直接切换到的目标场景 ID。
    /// 影响：执行后当前场景后续功能不会继续执行。
    /// </summary>
    [Serializable]
    public sealed class SceneJumpParameters : SceneFeatureParametersBase
    {
        /// <summary>
        /// 目标场景 ID。
        /// </summary>
        public string targetSceneId = string.Empty;

        public override bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(targetSceneId);
        }

        public override SceneFeatureParametersBase Clone()
        {
            return new SceneJumpParameters
            {
                targetSceneId = targetSceneId
            };
        }
    }

    /// <summary>
    /// 调用场景功能参数。
    /// 用途：保存需要作为子流程执行的目标场景 ID。
    /// 影响：子场景执行完成后，会继续执行当前场景后续功能。
    /// </summary>
    [Serializable]
    public sealed class CallSceneParameters : SceneFeatureParametersBase
    {
        /// <summary>
        /// 被调用的目标场景 ID。
        /// 约束：不能为空，且应指向同项目下可读取的场景配置。
        /// </summary>
        public string targetSceneId = string.Empty;

        public override bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(targetSceneId);
        }

        public override SceneFeatureParametersBase Clone()
        {
            return new CallSceneParameters
            {
                targetSceneId = targetSceneId
            };
        }
    }

    /// <summary>
    /// 角落头像功能参数。
    /// 用途：保存头像资源、锚点、偏移和持续时间等配置。
    /// </summary>
    [Serializable]
    public sealed class CornerPortraitParameters : SceneFeatureParametersBase
    {
        /// <summary>
        /// 头像资源路径。
        /// 影响：运行时据此加载头像图片，支持项目内相对路径和项目外绝对路径。
        /// </summary>
        public string portraitAssetPath = string.Empty;

        /// <summary>
        /// 屏幕锚点位置。
        /// </summary>
        public CornerAnchor anchor = CornerAnchor.BottomRight;

        /// <summary>
        /// X 轴偏移量。
        /// </summary>
        public float offsetX = 20f;

        /// <summary>
        /// Y 轴偏移量。
        /// </summary>
        public float offsetY = 20f;

        /// <summary>
        /// 缩放比例。
        /// 约束：必须大于 0。
        /// </summary>
        public float scale = 1f;

        /// <summary>
        /// 持续时间。
        /// 约束：0 表示持续整个场景，不允许为负数。
        /// </summary>
        public float durationSeconds;

        public override bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(portraitAssetPath)
                   && scale > 0f
                   && durationSeconds >= 0f;
        }

        public override SceneFeatureParametersBase Clone()
        {
            return new CornerPortraitParameters
            {
                portraitAssetPath = portraitAssetPath,
                anchor = anchor,
                offsetX = offsetX,
                offsetY = offsetY,
                scale = scale,
                durationSeconds = durationSeconds
            };
        }
    }

    /// <summary>
    /// 屏幕角落锚点枚举。
    /// 用途：统一描述 UI 或头像在屏幕上的定位参考点。
    /// </summary>
    public enum CornerAnchor
    {
        TopLeft,
        TopCenter,
        TopRight,
        CenterLeft,
        Center,
        CenterRight,
        BottomLeft,
        BottomCenter,
        BottomRight
    }
}
