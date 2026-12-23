    using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace VisualNovelTool.Runtime.Scenes.UI
{
    public sealed class SceneListItemDragHandler : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        // 当前列表项对应的场景文件路径用于在拖拽结束后回写手动排序结果。
        public string SceneFilePath { get; private set; }

        // 列表项根节点用于在拖拽时临时脱离布局并跟随鼠标移动。
        public RectTransform ItemRectTransform { get; private set; }

        // 布局元素用于拖拽时临时忽略布局系统，避免原位置无法插入占位。
        public LayoutElement ItemLayoutElement { get; private set; }

        // 画布组用于拖拽时关闭射线阻挡，避免自身拦截排序命中。
        public CanvasGroup ItemCanvasGroup { get; private set; }

        private SceneListPanel ownerPanel;

        private void Awake()
        {
            EnsureRuntimeComponents();
        }

        // 初始化时绑定所属面板和场景文件路径，后续拖拽回调只负责把事件转发给面板统一处理。
        public void Initialize(SceneListPanel panel, string sceneFilePath)
        {
            ownerPanel = panel;
            SceneFilePath = sceneFilePath;
            EnsureRuntimeComponents();
        }

        // 模板项和运行时克隆项都在这里补齐拖拽依赖组件，避免场景节点漏挂组件时直接抛异常。
        public void EnsureRuntimeComponents()
        {
            ItemRectTransform = GetComponent<RectTransform>();
            ItemLayoutElement = GetComponent<LayoutElement>() ?? gameObject.AddComponent<LayoutElement>();
            ItemCanvasGroup = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();

            if (ItemRectTransform != null && ItemLayoutElement.preferredHeight <= 0f)
            {
                ItemLayoutElement.preferredHeight = Mathf.Max(64f, ItemRectTransform.rect.height);
            }
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            EnsureRuntimeComponents();
            ownerPanel?.HandleItemBeginDrag(this, eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            EnsureRuntimeComponents();
            ownerPanel?.HandleItemDrag(this, eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            EnsureRuntimeComponents();
            ownerPanel?.HandleItemEndDrag(this, eventData);
        }
    }
}
