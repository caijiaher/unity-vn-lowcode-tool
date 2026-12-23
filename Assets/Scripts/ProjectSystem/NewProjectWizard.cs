using System;
using System.Collections.Generic;
using System.IO;
using SFB;
using UnityEngine;
using UnityEngine.UI;
using VisualNovelTool.Runtime.Core.UI;
using VisualNovelTool.Runtime.IO;

namespace VisualNovelTool.Runtime.Projects
{
    [Serializable]
    public sealed class ProjectTemplateManifest
    {
        // 模板标识用于模板复制和项目配置记录，要求在模板目录中保持唯一。
        public string templateId;

        // 模板显示名会展示在新建项目向导中，供创作者选择模板。
        public string displayName;

        // 模板说明用于解释模板预置内容和适用场景。
        public string description;

        // 默认宽度用于初始化项目设计分辨率。
        public int defaultWidth;

        // 默认高度用于初始化项目设计分辨率。
        public int defaultHeight;

        [NonSerialized] public string templateRootPath;
    }

    /// <summary>
    /// 项目创建结果数据传输对象，用于在新建项目向导和调用方之间传递创建成功的项目信息。
    /// </summary>
    public sealed class ProjectCreationResult
    {
        // 项目配置数据包含项目 ID、名称、分辨率等元数据，用于后续初始化和列表显示。
        public ProjectConfig ProjectConfig;

        // 项目根目录完整路径用于后续文件操作和资源加载，已规范化为统一格式。
        public string ProjectRootPath;
    }

    public sealed class NewProjectWizard : MonoBehaviour
    {
        // 说明文本在初始设计稿中预留的最小高度，用于保证短文本时界面不显得过空。
        private const float BaseTemplateDescriptionPreferredHeight = UIStyles.MinDescriptionHeight;

        // 新建项目对话框默认高度用于在说明文本较短时维持当前视觉比例。
        private const float BaseWizardDialogHeight = UIStyles.BaseDialogHeight;

        // 说明文本最长显示高度做一个上限，避免极长路径把按钮整体顶出屏幕。
        private const float MaxTemplateDescriptionPreferredHeight = UIStyles.MaxDescriptionHeight;

        // 路径预览做中间省略，兼顾可读性和布局稳定性。
        private const int MaxPreviewPathLength = UIStyles.MaxPathPreviewLength;

        // 整个新建项目遮罩层直接来自场景固定 UI，运行时只做显示和隐藏。
        private RectTransform overlayRoot;

        // 对话框根节点用于根据说明文本高度动态放大整体弹窗。
        private RectTransform dialogRoot;

        // 项目名称输入框直接决定项目目录和配置内容，因此是创建流程的核心输入。
        private InputField projectNameInputField;

        // 作者输入框用于初始化项目元数据，便于后续项目列表显示和区分。
        private InputField authorNameInputField;

        // 空白模板按钮用于创建干净工程。
        private Button blankTemplateButton;

        // 示例模板按钮用于创建带演示数据的工程。
        private Button sampleTemplateButton;

        // 模板说明文本用于提示当前模板会生成哪些初始结构。
        private Text templateDescriptionText;

        // 说明文本的布局元素用于在运行时根据内容调整所占高度。
        private LayoutElement templateDescriptionLayoutElement;

        // 状态文本用于反馈校验错误和创建成功结果，避免用户误判流程状态。
        private Text statusText;

        // 选择位置按钮通过系统文件夹选择器让创作者把新项目创建到自定义目录。
        private Button chooseProjectLocationButton;

        private readonly List<ProjectTemplateManifest> templates = new List<ProjectTemplateManifest>();
        private readonly Dictionary<string, ProjectTemplateManifest> templateLookup = new Dictionary<string, ProjectTemplateManifest>(StringComparer.OrdinalIgnoreCase);

        private Action<ProjectCreationResult> createSuccessCallback;
        private Action<string> createFailedCallback;
        private bool initialized;
        private string selectedTemplateId = string.Empty;
        private string selectedProjectsRootPath = string.Empty;

        public void Initialize()
        {
            if (initialized)
            {
                return;
            }

            CacheUiReferences();
            RegisterButtonEvents();
            Hide();
            initialized = true;
        }

        // 模板清单每次弹窗打开都重新扫描 StreamingAssets，确保新增模板在运行时工具里可立即被发现。
        public IReadOnlyList<ProjectTemplateManifest> LoadAvailableTemplates()
        {
            templates.Clear();
            templateLookup.Clear();

            DirectoryManager.CreateDirectory(PathManager.TemplatesRootPath);
            string[] templateDirectories = DirectoryManager.GetDirectories(PathManager.TemplatesRootPath, "*", false);
            for (int i = 0; i < templateDirectories.Length; i++)
            {
                string templateId = Path.GetFileName(templateDirectories[i]);
                string manifestPath = PathManager.GetTemplateManifestPath(templateId);
                if (!FileManager.TryReadJson(manifestPath, out ProjectTemplateManifest manifest) || manifest == null)
                {
                    continue;
                }

                manifest.templateId = string.IsNullOrWhiteSpace(manifest.templateId) ? templateId : manifest.templateId;
                manifest.templateRootPath = templateDirectories[i];
                templates.Add(manifest);
                templateLookup[manifest.templateId] = manifest;
            }

            return templates;
        }

        public void Show(Action<ProjectCreationResult> onCreated, Action<string> onCreateFailed)
        {
            Initialize();

            createSuccessCallback = onCreated;
            createFailedCallback = onCreateFailed;

            LoadAvailableTemplates();
            projectNameInputField.text = string.Empty;
            authorNameInputField.text = string.Empty;
            statusText.text = string.Empty;
            statusText.color = UIStyles.StatusWarning;
            selectedProjectsRootPath = ToolsConfig.Load().GetProjectsRootPath();
            overlayRoot.gameObject.SetActive(true);

            RefreshTemplateButtons();
            SelectDefaultTemplate();
            RefreshTemplateDescription();
        }

        public void Hide()
        {
            if (overlayRoot != null)
            {
                overlayRoot.gameObject.SetActive(false);
            }
        }

        // 新建项目会复制模板目录、生成项目配置并同步更新 ToolsConfig，任何一步失败都要整体回滚。
        public bool TryCreateProject(
            ProjectTemplateManifest manifest,
            string projectName,
            string authorName,
            string projectsRootPath,
            out ProjectCreationResult result,
            out string errorMessage)
        {
            result = null;
            errorMessage = string.Empty;

            if (manifest == null)
            {
                errorMessage = "未找到可用模板。";
                return false;
            }

            string trimmedProjectName = projectName?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trimmedProjectName))
            {
                errorMessage = "项目名称不能为空。";
                return false;
            }

            string normalizedProjectsRootPath = PathManager.GetProjectsRootPath(projectsRootPath);
            string projectRootPath = string.Empty;
            try
            {
                projectRootPath = PathManager.GetProjectRootPath(trimmedProjectName, normalizedProjectsRootPath);
            }
            catch (Exception exception)
            {
                errorMessage = exception.Message;
                return false;
            }

            if (DirectoryManager.Exists(projectRootPath))
            {
                errorMessage = $"已存在同名项目: {trimmedProjectName}";
                return false;
            }

            try
            {
                DirectoryManager.CreateDirectory(normalizedProjectsRootPath);
                DirectoryManager.CreateDirectory(projectRootPath);
                CopyTemplateContents(manifest, projectRootPath);

                int width = manifest.defaultWidth > 0 ? manifest.defaultWidth : 1920;
                int height = manifest.defaultHeight > 0 ? manifest.defaultHeight : 1080;
                ProjectConfig projectConfig = ProjectConfig.CreateNew(trimmedProjectName, authorName, manifest.templateId, width, height);

                string projectConfigPath = PathManager.GetProjectJsonPathByRoot(projectRootPath);
                FileManager.WriteJson(projectConfigPath, projectConfig);

                ToolsConfig toolsConfig = ToolsConfig.Load();
                toolsConfig.SetProjectsRootPath(normalizedProjectsRootPath);
                toolsConfig.RegisterRecentProject(projectRootPath, projectConfig.projectId);
                toolsConfig.Save();

                result = new ProjectCreationResult
                {
                    ProjectConfig = projectConfig,
                    ProjectRootPath = projectRootPath
                };
                return true;
            }
            catch (Exception exception)
            {
                // 创建失败时回滚半成品目录，避免项目列表中出现无法打开的脏工程。
                if (DirectoryManager.Exists(projectRootPath))
                {
                    DirectoryManager.DeleteDirectory(projectRootPath, true);
                }

                errorMessage = $"创建项目失败: {exception.Message}";
                return false;
            }
        }

        private void CacheUiReferences()
        {
            overlayRoot = RequireChild<RectTransform>("ProjectModalLayer/NewProjectWizardOverlay");
            dialogRoot = RequireChild<RectTransform>("ProjectModalLayer/NewProjectWizardOverlay/NewProjectWizardDialog");
            blankTemplateButton = RequireChild<Button>("ProjectModalLayer/NewProjectWizardOverlay/NewProjectWizardDialog/TemplateButtons/BlankTemplateButton");
            sampleTemplateButton = RequireChild<Button>("ProjectModalLayer/NewProjectWizardOverlay/NewProjectWizardDialog/TemplateButtons/SampleTemplateButton");
            templateDescriptionText = RequireChild<Text>("ProjectModalLayer/NewProjectWizardOverlay/NewProjectWizardDialog/TemplateDescriptionText");
            templateDescriptionLayoutElement = templateDescriptionText.GetComponent<LayoutElement>();
            projectNameInputField = RequireChild<InputField>("ProjectModalLayer/NewProjectWizardOverlay/NewProjectWizardDialog/ProjectNameInputField");
            authorNameInputField = RequireChild<InputField>("ProjectModalLayer/NewProjectWizardOverlay/NewProjectWizardDialog/AuthorNameInputField");
            statusText = RequireChild<Text>("ProjectModalLayer/NewProjectWizardOverlay/NewProjectWizardDialog/WizardStatusText");
            chooseProjectLocationButton = RequireChild<Button>("ProjectModalLayer/NewProjectWizardOverlay/NewProjectWizardDialog/WizardButtons/ChooseProjectLocationButton");

            Button cancelButton = RequireChild<Button>("ProjectModalLayer/NewProjectWizardOverlay/NewProjectWizardDialog/WizardButtons/WizardCancelButton");
            Button createButton = RequireChild<Button>("ProjectModalLayer/NewProjectWizardOverlay/NewProjectWizardDialog/WizardButtons/CreateProjectButton");

            cancelButton.onClick.RemoveAllListeners();
            cancelButton.onClick.AddListener(Hide);

            createButton.onClick.RemoveAllListeners();
            createButton.onClick.AddListener(HandleCreateClicked);
        }

        private void RegisterButtonEvents()
        {
            blankTemplateButton.onClick.RemoveAllListeners();
            blankTemplateButton.onClick.AddListener(() => SelectTemplate("Blank"));

            sampleTemplateButton.onClick.RemoveAllListeners();
            sampleTemplateButton.onClick.AddListener(() => SelectTemplate("Sample"));

            chooseProjectLocationButton.onClick.RemoveAllListeners();
            chooseProjectLocationButton.onClick.AddListener(HandleChooseProjectLocationClicked);

            projectNameInputField.onValueChanged.RemoveAllListeners();
            projectNameInputField.onValueChanged.AddListener(_ => RefreshTemplateDescription());
        }

        private void RefreshTemplateButtons()
        {
            bool hasBlankTemplate = templateLookup.ContainsKey("Blank");
            bool hasSampleTemplate = templateLookup.ContainsKey("Sample");

            blankTemplateButton.interactable = hasBlankTemplate;
            sampleTemplateButton.interactable = hasSampleTemplate;

            ApplyTemplateButtonStyle(blankTemplateButton, false);
            ApplyTemplateButtonStyle(sampleTemplateButton, false);
        }

        private void SelectDefaultTemplate()
        {
            if (templateLookup.ContainsKey("Blank"))
            {
                SelectTemplate("Blank");
                return;
            }

            if (templateLookup.ContainsKey("Sample"))
            {
                SelectTemplate("Sample");
                return;
            }

            selectedTemplateId = string.Empty;
            RefreshTemplateDescription();
        }

        private void SelectTemplate(string templateId)
        {
            if (!templateLookup.TryGetValue(templateId, out ProjectTemplateManifest manifest))
            {
                selectedTemplateId = string.Empty;
                ApplyTemplateButtonStyle(blankTemplateButton, false);
                ApplyTemplateButtonStyle(sampleTemplateButton, false);
                RefreshTemplateDescription();
                return;
            }

            selectedTemplateId = templateId;
            ApplyTemplateButtonStyle(blankTemplateButton, string.Equals(templateId, "Blank", StringComparison.OrdinalIgnoreCase));
            ApplyTemplateButtonStyle(sampleTemplateButton, string.Equals(templateId, "Sample", StringComparison.OrdinalIgnoreCase));
            RefreshTemplateDescription();
        }

        private void ApplyTemplateButtonStyle(Button button, bool selected)
        {
            Image background = button.GetComponent<Image>();
            if (background != null)
            {
                background.color = selected
                    ? new Color(0.23f, 0.56f, 0.86f, 1f)
                    : new Color(0.28f, 0.33f, 0.44f, 1f);
            }
        }

        private void HandleCreateClicked()
        {
            if (!templateLookup.TryGetValue(selectedTemplateId, out ProjectTemplateManifest selectedTemplate))
            {
                ReportError("请先选择一个有效模板。");
                return;
            }

            if (!TryCreateProject(
                    selectedTemplate,
                    projectNameInputField.text,
                    authorNameInputField.text,
                    selectedProjectsRootPath,
                    out ProjectCreationResult result,
                    out string errorMessage))
            {
                ReportError(errorMessage);
                return;
            }
            
            statusText.color = UIStyles.StatusSuccess;
            statusText.text = $"项目已创建: {result.ProjectConfig.projectName}";
            createSuccessCallback?.Invoke(result);
            Hide();
        }

        // 项目位置选择结果只记录“项目根目录”，真正项目文件夹名仍由项目名称决定，避免目录层级失控。
        private void HandleChooseProjectLocationClicked()
        {
            string dialogRootPath = DirectoryManager.Exists(selectedProjectsRootPath)
                ? selectedProjectsRootPath
                : PathManager.DefaultProjectsRootPath;

            string[] selectedDirectories = StandaloneFileBrowser.OpenFolderPanel("选择项目根目录", dialogRootPath, false);
            if (selectedDirectories == null || selectedDirectories.Length == 0 || string.IsNullOrWhiteSpace(selectedDirectories[0]))
            {
                return;
            }

            selectedProjectsRootPath = PathManager.GetProjectsRootPath(selectedDirectories[0]);
            statusText.color = UIStyles.StatusInfo;
            statusText.text = $"已选择项目目录：{selectedProjectsRootPath}";
            RefreshTemplateDescription();
        }

        private void ReportError(string errorMessage)
        {
            statusText.color = UIStyles.StatusError;
            statusText.text = errorMessage;
            createFailedCallback?.Invoke(errorMessage);
        }

        // 说明区同时展示模板内容、分辨率和目标目录预览，让创作者在创建前就能确认最终落盘位置。
        private void RefreshTemplateDescription()
        {
            string normalizedProjectsRootPath = PathManager.GetProjectsRootPath(selectedProjectsRootPath);
            string previewProjectName = projectNameInputField == null || string.IsNullOrWhiteSpace(projectNameInputField.text)
                ? "新项目名称"
                : projectNameInputField.text.Trim();

            string locationMode = PathManager.IsDefaultProjectsRootPath(normalizedProjectsRootPath)
                ? "默认工具目录"
                : "自定义目录";
            string compactProjectsRootPath = GetCompactPathForUi(normalizedProjectsRootPath);

            if (!templateLookup.TryGetValue(selectedTemplateId, out ProjectTemplateManifest manifest))
            {
                templateDescriptionText.text =
                    "未找到可用模板，请检查 StreamingAssets/Templates。\n\n" +
                    $"项目位置（{locationMode}）:\n{compactProjectsRootPath}\n" +
                    $"项目文件夹名: {previewProjectName}";
                RefreshTemplateDescriptionLayout();
                return;
            }

            templateDescriptionText.text =
                $"{manifest.description}\n默认分辨率: {manifest.defaultWidth} x {manifest.defaultHeight}\n\n" +
                $"项目位置（{locationMode}）:\n{compactProjectsRootPath}\n" +
                $"项目文件夹名: {previewProjectName}";
            RefreshTemplateDescriptionLayout();
        }

        // 文本高度随内容动态变化，但弹窗总高度做了上限控制，避免长路径或长说明把底部按钮顶出可视区域。
        private void RefreshTemplateDescriptionLayout()
        {
            if (templateDescriptionText == null || templateDescriptionLayoutElement == null || dialogRoot == null)
            {
                return;
            }

            Canvas.ForceUpdateCanvases();

            float textWidth = Mathf.Max(1f, templateDescriptionText.rectTransform.rect.width);
            TextGenerationSettings generationSettings = templateDescriptionText.GetGenerationSettings(new Vector2(textWidth, 0f));
            float preferredHeight = templateDescriptionText.cachedTextGeneratorForLayout.GetPreferredHeight(templateDescriptionText.text, generationSettings)
                                    / templateDescriptionText.pixelsPerUnit;

            float clampedHeight = Mathf.Clamp(preferredHeight + 10f, BaseTemplateDescriptionPreferredHeight, MaxTemplateDescriptionPreferredHeight);
            templateDescriptionLayoutElement.preferredHeight = clampedHeight;
            dialogRoot.SetSizeWithCurrentAnchors(
                RectTransform.Axis.Vertical,
                BaseWizardDialogHeight + Mathf.Max(0f, clampedHeight - BaseTemplateDescriptionPreferredHeight));

            LayoutRebuilder.ForceRebuildLayoutImmediate(dialogRoot);
        }

        private string GetCompactPathForUi(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Length <= MaxPreviewPathLength)
            {
                return path;
            }

            int headLength = 28;
            int tailLength = MaxPreviewPathLength - headLength - 3;
            return $"{path.Substring(0, headLength)}...{path.Substring(path.Length - tailLength)}";
        }

        // 复制模板时跳过 template.json，只把真正属于项目骨架的目录和文件复制到新项目中。
        private void CopyTemplateContents(ProjectTemplateManifest manifest, string projectRootPath)
        {
            string[] directories = Directory.GetDirectories(manifest.templateRootPath);
            for (int i = 0; i < directories.Length; i++)
            {
                string destinationDirectory = PathManager.Combine(projectRootPath, Path.GetFileName(directories[i]));
                DirectoryManager.CopyDirectory(directories[i], destinationDirectory, true);
            }

            string[] files = Directory.GetFiles(manifest.templateRootPath);
            for (int i = 0; i < files.Length; i++)
            {
                if (string.Equals(Path.GetFileName(files[i]), "template.json", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string destinationFile = PathManager.Combine(projectRootPath, Path.GetFileName(files[i]));
                FileManager.CopyFile(files[i], destinationFile, true);
            }
        }

        private T RequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            if (target == null)
            {
                throw new InvalidOperationException($"找不到新建项目向导节点: {path}");
            }

            T component = target.GetComponent<T>();
            if (component == null)
            {
                throw new InvalidOperationException($"节点缺少组件 {typeof(T).Name}: {path}");
            }

            return component;
        }
    }
}
