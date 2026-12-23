using UnityEngine;

namespace VisualNovelTool.Runtime.Core.UI
{
    /// <summary>
    /// UI 样式配置常量，集中管理颜色、尺寸、间距等魔法值，便于统一主题切换和维护。
    /// 所有运行时 UI 相关的视觉常量都应在此定义，避免硬编码分散在多个脚本中。
    /// </summary>
    public static class UIStyles
    {
        #region Colors - 颜色配置

        /// <summary>
        /// 状态文本颜色：警告/提示色，用于反馈需要注意的信息。
        /// RGB(242, 191, 92) / #F2BF5C
        /// </summary>
        public static readonly Color StatusWarning = new Color(0.95f, 0.75f, 0.36f, 1f);

        /// <summary>
        /// 状态文本颜色：成功色，用于反馈操作成功。
        /// RGB(107, 219, 143) / #6BDB8F
        /// </summary>
        public static readonly Color StatusSuccess = new Color(0.42f, 0.86f, 0.56f, 1f);

        /// <summary>
        /// 状态文本颜色：错误色，用于反馈操作失败或严重错误。
        /// RGB(245, 115, 115) / #F57373
        /// </summary>
        public static readonly Color StatusError = new Color(0.96f, 0.45f, 0.45f, 1f);

        /// <summary>
        /// 状态文本颜色：信息强调色，用于突出显示重要提示。
        /// RGB(242, 207, 105) / #F2CF69
        /// </summary>
        public static readonly Color StatusInfo = new Color(0.95f, 0.81f, 0.41f, 1f);

        /// <summary>
        /// 删除确认标题颜色：危险操作警示色。
        /// RGB(245, 133, 133) / #F58585
        /// </summary>
        public static readonly Color DangerTitle = new Color(0.96f, 0.52f, 0.52f, 1f);

        /// <summary>
        /// 普通文本颜色：默认正文文本颜色。
        /// RGB(225, 229, 244) / #E1E5F4
        /// </summary>
        public static readonly Color TextPrimary = new Color(0.88f, 0.9f, 0.96f, 1f);

        /// <summary>
        /// 按钮选中状态背景色：主色调高亮。
        /// RGB(59, 143, 220) / #3B8FDC
        /// </summary>
        public static readonly Color ButtonSelected = new Color(0.23f, 0.56f, 0.86f, 1f);

        /// <summary>
        /// 按钮默认状态背景色：中性深色背景。
        /// RGB(71, 84, 112) / #475470
        /// </summary>
        public static readonly Color ButtonDefault = new Color(0.28f, 0.33f, 0.44f, 1f);

        #endregion

        #region Sizes - 尺寸配置

        /// <summary>
        /// 模板说明文本最小高度，保证短文本时界面不显得过空。
        /// </summary>
        public const float MinDescriptionHeight = 88f;

        /// <summary>
        /// 模板说明文本最大高度，防止极长文本把按钮顶出可视区域。
        /// </summary>
        public const float MaxDescriptionHeight = 180f;

        /// <summary>
        /// 基础对话框高度，用于维持弹窗的视觉比例。
        /// </summary>
        public const float BaseDialogHeight = 520f;

        /// <summary>
        /// 路径预览文本最大长度，超过此长度会进行中间省略处理。
        /// </summary>
        public const int MaxPathPreviewLength = 56;

        /// <summary>
        /// 路径预览头部保留字符数，用于保持路径起始部分的可读性。
        /// </summary>
        public const int PathPreviewHeadLength = 28;

        #endregion

        #region Spacing - 间距配置

        /// <summary>
        /// 标准按钮内边距，用于统一按钮内容物的舒适区。
        /// </summary>
        public const float StandardButtonPadding = 10f;

        /// <summary>
        /// 列表项之间的垂直间距，用于保持列表的呼吸感。
        /// </summary>
        public const float ListItemSpacing = 4f;

        #endregion
    }
}
