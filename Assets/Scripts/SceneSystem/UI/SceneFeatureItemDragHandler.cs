using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace VisualNovelTool.Runtime.Scenes.UI
{
    public sealed class SceneFeatureItemDragHandler : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        // 当前功能项标识用于拖拽结束后回写场景功能执行顺序。
        public string FeatureId { get; private set; }

        // 列表项根节点用于拖拽时临时脱离布局并跟随鼠标。
        public RectTransform ItemRectTransform { get; private set; }

        // 布局元素用于拖拽时临时忽略布局系统，避免占位插入失败。
        public LayoutElement ItemLayoutElement { get; private set; }

        // 画布组用于拖拽时关闭射线阻挡，避免自身截断排序命中。
        public CanvasGroup ItemCanvasGroup { get; private set; }

        private SceneListPanel ownerPanel;

        private void Awake()
        {
            EnsureRuntimeComponents();
        }

        // 初始化时绑定所属面板和功能标识，拖拽回调只负责事件转发。
        public void Initialize(SceneListPanel panel, string featureId)
        {
            ownerPanel = panel;
            FeatureId = featureId;
            EnsureRuntimeComponents();
        }

        // 模板项和运行时克隆项统一补齐拖拽依赖组件，防止场景漏挂导致流程中断。
        public void EnsureRuntimeComponents()
        {
            ItemRectTransform = GetComponent<RectTransform>();
            ItemLayoutElement = GetComponent<LayoutElement>() ?? gameObject.AddComponent<LayoutElement>();
            ItemCanvasGroup = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();

            if (ItemRectTransform != null && ItemLayoutElement.preferredHeight <= 0f)
            {
                ItemLayoutElement.preferredHeight = Mathf.Max(52f, ItemRectTransform.rect.height);
            }
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            EnsureRuntimeComponents();
            ownerPanel?.HandleFeatureItemBeginDrag(this, eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            EnsureRuntimeComponents();
            ownerPanel?.HandleFeatureItemDrag(this, eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            EnsureRuntimeComponents();
            ownerPanel?.HandleFeatureItemEndDrag(this, eventData);
        }
    }
}
