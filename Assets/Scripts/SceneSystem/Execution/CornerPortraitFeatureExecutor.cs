using System.Collections;
using UnityEngine;

namespace VisualNovelTool.Runtime.Scenes.Execution
{
    /// <summary>
    /// 角落头像功能执行器。
    /// 用途：在屏幕角落显示角色头像，支持位置、大小自定义。
    /// </summary>
    public sealed class CornerPortraitFeatureExecutor : ISceneFeatureExecutor
    {
        public string FeatureId => "CornerPortrait";

        public FeatureExecutionPhase ExecutionPhase => FeatureExecutionPhase.Display;

        public IEnumerator Execute(SceneFeatureConfig config, SceneExecutionContext context)
        {
            // 解析头像参数
            CornerPortraitParameters parameters = config.GetParameters<CornerPortraitParameters>();

            if (!parameters.IsValid())
            {
                Debug.LogWarning($"场景 {context.SceneConfig.sceneId} 的角落头像配置无效。");
                yield break;
            }

            // 计算实际位置
            Vector2 offset = new Vector2(parameters.offsetX, parameters.offsetY);

            // 根据锚点调整偏移方向
            offset = AdjustOffsetByAnchor(parameters.anchor, offset);

            // 显示头像精灵
            context.ShowSprite(
                parameters.portraitAssetPath,
                parameters.anchor,
                offset,
                parameters.scale);

            // 如果设置了持续时间，则在时间到后隐藏
            if (parameters.durationSeconds > 0f)
            {
                yield return new WaitForSeconds(parameters.durationSeconds);
                context.HideUIElement(UIElementType.CornerPortrait);
            }
            else
            {
                // 持续整个场景，不需要自动隐藏
                yield break;
            }
        }

        /// <summary>
        /// 根据锚点调整偏移方向。
        /// 例如：左下角锚点的 X 偏移应该是正值（向右），Y 偏移也是正值（向上）。
        /// </summary>
        private Vector2 AdjustOffsetByAnchor(CornerAnchor anchor, Vector2 offset)
        {
            switch (anchor)
            {
                case CornerAnchor.TopLeft:
                    // 左上角：X 向右为正，Y 向下为负
                    return new Vector2(Mathf.Abs(offset.x), -Mathf.Abs(offset.y));

                case CornerAnchor.TopCenter:
                    // 顶部居中：X 不偏移，Y 向下为负
                    return new Vector2(0f, -Mathf.Abs(offset.y));

                case CornerAnchor.TopRight:
                    // 右上角：X 向左为负，Y 向下为负
                    return new Vector2(-Mathf.Abs(offset.x), -Mathf.Abs(offset.y));

                case CornerAnchor.CenterLeft:
                    // 左侧居中：X 向右为正，Y 不偏移
                    return new Vector2(Mathf.Abs(offset.x), 0f);

                case CornerAnchor.CenterRight:
                    // 右侧居中：X 向左为负，Y 不偏移
                    return new Vector2(-Mathf.Abs(offset.x), 0f);

                case CornerAnchor.BottomLeft:
                    // 左下角：X 向右为正，Y 向上为正
                    return new Vector2(Mathf.Abs(offset.x), Mathf.Abs(offset.y));

                case CornerAnchor.BottomCenter:
                    // 底部居中：X 不偏移，Y 向上为正
                    return new Vector2(0f, Mathf.Abs(offset.y));

                case CornerAnchor.BottomRight:
                    // 右下角：X 向左为负，Y 向上为正
                    return new Vector2(-Mathf.Abs(offset.x), Mathf.Abs(offset.y));

                case CornerAnchor.Center:
                default:
                    // 正中央：使用原始偏移
                    return offset;
            }
        }
    }
}
