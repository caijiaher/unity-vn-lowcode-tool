using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using VisualNovelTool.Runtime.Characters.UI;
using VisualNovelTool.Runtime.IO;
using VisualNovelTool.Runtime.Projects;
using VisualNovelTool.Runtime.Scenes.Execution;

namespace VisualNovelTool.Runtime.Scenes.UI
{
    /// <summary>
    /// 场景运行时播放器面板。
    /// 用途：复用场景内固定 UGUI 节点承接背景、立绘、对白、分支和 BGM 播放，不再依赖 Debug.Log 充当演出结果。
    /// 约束：只负责运行时 UI 呈现与输入等待，不承担场景调度、配置读写和业务编排。
    /// </summary>
    public sealed class SceneRuntimePlayerPanel : MonoBehaviour
    {
        // 用途：对白打字机默认按“每秒字符数”控制，便于后续直接挂接到设置面板的阅读速度选项。
        private const float DefaultDialogueCharactersPerSecond = 32f;

        // 用途：限制打字机最低速度，避免外部传入 0 或负数导致协程无法推进。
        private const float MinimumDialogueCharactersPerSecond = 1f;

        // 用途：限制打字机最高速度，避免后续扩展设置时把显示节奏拉到不可读范围。
        private const float MaximumDialogueCharactersPerSecond = 120f;

        // 用途：设置菜单里调整音量时采用的步进值，既能看出变化，又不会一次跳动过大。
        private const float MasterVolumeStep = 0.1f;

        // 用途：限制对白字号范围，避免过小难读或过大挤坏对白框布局。
        private const int MinimumDialogueFontSize = 20;
        private const int MaximumDialogueFontSize = 40;
        private const int DialogueFontSizeStep = 2;

        // 用途：设置菜单里调整打字机速度时采用固定步进，便于快速试出合适阅读节奏。
        private const float DialogueCharactersPerSecondStep = 8f;

        // 运行时播放器根节点固定挂在 WorkspaceRoot 下，播放时显示、退出时隐藏。
        private RectTransform runtimePlayerRoot;

        // 背景层用于展示当前场景背景图，始终铺满播放器区域。
        private Image backgroundImage;

        // 主立绘层用于展示场景主体角色立绘，与角落头像层分离避免互相覆盖。
        private Image portraitImage;

        // 角落头像层用于显示 CornerPortrait 功能的头像，不影响主立绘布局。
        private Image cornerPortraitImage;

        // 对白与状态文本用于反馈当前播放内容和缺失资源等运行时提示。
        private Text speakerText;
        private Text dialogueText;
        private Text playerStatusText;

        // 选择面板用于展示分支按钮模板克隆结果，保持固定 UGUI 结构。
        private RectTransform choicePanelRoot;
        private RectTransform choiceListContent;
        private Button choiceButtonTemplate;

        // 根面板用于控制 Esc 退出后返回首页还是项目工作区，避免运行时播放器直接假定固定返回路径。
        private GameObject browserRootObject;
        private GameObject workspaceRootObject;

        // 编辑态节点在播放时需要隐藏，避免编辑器工作区和播放器同时可见。
        private GameObject workspaceTitleObject;
        private GameObject workspaceInfoObject;
        private GameObject sceneManagementObject;
        private GameObject characterManagementObject;
        private GameObject returnToBrowserButtonObject;

        // 播放前的原始显隐状态需要逐项记录，退出预览时按原状态恢复，不能简单全部显示。
        private bool workspaceTitleWasActive;
        private bool workspaceInfoWasActive;
        private bool sceneManagementWasActive;
        private bool characterManagementWasActive;
        private bool returnToBrowserButtonWasActive;

        // BGM 音频源统一挂在当前面板所在物体上，避免新增平行音频管理器。
        private AudioSource bgmAudioSource;

        // 运行时等待状态用于对白点击继续和分支选择，保证执行器协程可正确挂起。
        private bool waitingForAdvance;
        private bool advanceRequested;
        private bool waitingForChoice;
        private bool isPlaybackActive;
        private bool isProjectStartMenuActive;
        // 用途：标记当前是否停留在开始菜单的设置子页，决定 Esc 是返回主菜单还是退出整个菜单。
        private bool isProjectSettingsMenuActive;
        // 用途：记录当前开始菜单关闭后应回到哪里，保证首页入口和项目内入口可以走不同返回路径。
        private RuntimeExitDestination currentMenuExitDestination = RuntimeExitDestination.ProjectWorkspace;
        // 用途：记录当前预览 Esc 退出后的返回目标，避免一律回到项目工作区。
        private RuntimeExitDestination currentPlaybackExitDestination = RuntimeExitDestination.ProjectWorkspace;
        // 用途：保证一次运行时会话只缓存一次编辑区显隐状态，避免从开始菜单切到播放时把缓存覆盖成全隐藏状态。
        private bool hasCachedEditorWorkspaceVisibility;

        // 当前已加载的贴图、精灵和音频片段需要在切换内容时及时释放，避免持续堆积内存。
        private Texture2D backgroundTexture;
        private Sprite backgroundSprite;
        private Texture2D portraitTexture;
        private Sprite portraitSprite;
        private Texture2D cornerPortraitTexture;
        private Sprite cornerPortraitSprite;
        private AudioClip bgmClip;
        private Coroutine dialogueTypewriterCoroutine;
        private string currentDialogueFullText = string.Empty;
        private float dialogueCharactersPerSecond = DefaultDialogueCharactersPerSecond;
        // 用途：缓存当前全局音量，供设置菜单回显并统一写回 AudioListener。
        private float masterVolume = 1f;
        // 用途：缓存当前对白正文字号，供设置菜单回显并即时刷新对白框。
        private int dialogueFontSize = 28;
        private bool isDialogueTyping;

        // 用途：开始菜单和设置菜单共用同一套回调与项目信息，避免在菜单切页时丢失当前上下文。
        private ProjectConfig currentMenuProjectConfig;
        private Action currentMenuStartGameAction;
        private Action currentMenuLoadGameAction;
        private Action currentMenuOpenSettingsAction;
        private Action currentMenuExitAction;

        private bool initialized;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void Update()
        {
            if (isProjectStartMenuActive && Input.GetKeyDown(KeyCode.Escape))
            {
                if (isProjectSettingsMenuActive)
                {
                    BuildProjectStartMenuView();
                    return;
                }

                HideProjectStartMenu();
                return;
            }

            if (isProjectStartMenuActive)
            {
                return;
            }

            if (isPlaybackActive && Input.GetKeyDown(KeyCode.Escape))
            {
                // Esc 主动退出预览时要先停掉场景执行协程，避免旧流程在后台继续刷新 UI 或重播 BGM。
                GetComponent<SceneRuntimeExecutor>()?.StopCurrentExecution();
                EndPlayback();
                return;
            }

            if (!isPlaybackActive || waitingForChoice)
            {
                return;
            }

            bool advanceInputTriggered = Input.GetMouseButtonDown(0)
                                         || Input.GetKeyDown(KeyCode.Space)
                                         || Input.GetKeyDown(KeyCode.Return);
            if (!advanceInputTriggered)
            {
                return;
            }

            // 用途：对白仍在打字时，首次点击只补全文字，不直接推进后续流程，保持视觉小说常见的阅读节奏。
            if (isDialogueTyping)
            {
                CompleteDialogueTypewriterImmediately();
                return;
            }

            if (waitingForAdvance)
            {
                advanceRequested = true;
            }
        }

        private void OnDestroy()
        {
            StopDialogueTypewriter();
            ReleaseLoadedVisuals();
            SetStatus(string.Empty);
            ReleaseLoadedAudio();
        }

        /// <summary>
        /// 进入播放态。
        /// 用途：显示播放器并隐藏编辑区，保证创作者预览时只看到运行时演出界面。
        /// </summary>
        public void BeginPlayback(
            SceneConfig sceneConfig,
            RuntimeExitDestination exitDestination = RuntimeExitDestination.ProjectWorkspace)
        {
            if (!EnsureInitialized())
            {
                return;
            }

            isProjectStartMenuActive = false;
            EnsureEditorWorkspaceVisibilityCached();
            isPlaybackActive = true;
            currentPlaybackExitDestination = exitDestination;
            runtimePlayerRoot.gameObject.SetActive(true);
            runtimePlayerRoot.SetAsLastSibling();
            SetEditorWorkspaceVisible(false);
            ClearRuntimePresentationState();
            SetStatus($"正在预览场景：{GetDisplaySceneName(sceneConfig)}，按 Esc 返回编辑。");
        }

        /// <summary>
        /// 退出播放态。
        /// 用途：按当前会话配置返回首页或项目工作区，并清空运行时 UI 残留状态，避免上次预览内容污染后续编辑。
        /// </summary>
        public void EndPlayback()
        {
            if (!EnsureInitialized())
            {
                return;
            }

            isProjectStartMenuActive = false;
            isPlaybackActive = false;
            waitingForAdvance = false;
            advanceRequested = false;
            waitingForChoice = false;
            runtimePlayerRoot.gameObject.SetActive(false);
            ClearRuntimePresentationState();
            ApplyExitDestination(currentPlaybackExitDestination);
            currentPlaybackExitDestination = RuntimeExitDestination.ProjectWorkspace;
        }

        /// <summary>
        /// 显示背景图。
        /// 用途：在场景准备阶段直接切换背景图，保证后续对白和立绘在正确背景上演出。
        /// </summary>
        public void ShowBackground(string storedPath, string projectRootPath)
        {
            if (!EnsureInitialized())
            {
                return;
            }

            if (!TryLoadSpriteFromStoredPath(
                    storedPath,
                    projectRootPath,
                    ref backgroundTexture,
                    ref backgroundSprite,
                    out Sprite loadedSprite,
                    out string errorMessage))
            {
                backgroundImage.sprite = null;
                backgroundImage.color = new Color(1f, 1f, 1f, 0f);
                SetStatus(string.IsNullOrWhiteSpace(storedPath) ? "当前场景未设置背景图。" : errorMessage, true);
                return;
            }

            backgroundImage.sprite = loadedSprite;
            backgroundImage.preserveAspect = false;
            backgroundImage.color = Color.white;
            SetStatus($"背景已更新：{Path.GetFileName(storedPath)}");
        }

        /// <summary>
        /// 显示主立绘。
        /// 用途：在展示阶段刷新主要角色立绘，保持对白和角色表现同步。
        /// </summary>
        public void ShowPortrait(string storedPath, string projectRootPath)
        {
            if (!EnsureInitialized())
            {
                return;
            }

            if (!TryLoadSpriteFromStoredPath(
                    storedPath,
                    projectRootPath,
                    ref portraitTexture,
                    ref portraitSprite,
                    out Sprite loadedSprite,
                    out string errorMessage))
            {
                portraitImage.sprite = null;
                portraitImage.color = new Color(1f, 1f, 1f, 0f);
                SetStatus(string.IsNullOrWhiteSpace(storedPath) ? "当前场景未设置主立绘。" : errorMessage, true);
                return;
            }

            portraitImage.sprite = loadedSprite;
            portraitImage.preserveAspect = true;
            portraitImage.color = Color.white;
            SetStatus($"主立绘已更新：{Path.GetFileName(storedPath)}");
        }

        /// <summary>
        /// 显示角落头像。
        /// 用途：承接 CornerPortrait 功能，并根据锚点与偏移更新头像位置。
        /// </summary>
        public void ShowCornerPortrait(string storedPath, string projectRootPath, CornerAnchor anchor, Vector2 offset, float scale)
        {
            if (!EnsureInitialized())
            {
                return;
            }

            if (!TryLoadSpriteFromStoredPath(
                    storedPath,
                    projectRootPath,
                    ref cornerPortraitTexture,
                    ref cornerPortraitSprite,
                    out Sprite loadedSprite,
                    out string errorMessage))
            {
                cornerPortraitImage.sprite = null;
                cornerPortraitImage.color = new Color(1f, 1f, 1f, 0f);
                SetStatus(string.IsNullOrWhiteSpace(storedPath) ? "角落头像未设置。" : errorMessage, true);
                return;
            }

            RectTransform portraitRect = cornerPortraitImage.rectTransform;
            Vector2 anchorValue = ConvertAnchor(anchor);
            portraitRect.anchorMin = anchorValue;
            portraitRect.anchorMax = anchorValue;
            portraitRect.pivot = anchorValue;
            portraitRect.anchoredPosition = offset;
            portraitRect.localScale = Vector3.one * Mathf.Max(0.1f, scale);

            cornerPortraitImage.sprite = loadedSprite;
            cornerPortraitImage.preserveAspect = true;
            cornerPortraitImage.color = Color.white;
            SetStatus($"角落头像已更新：{Path.GetFileName(storedPath)}");
        }

        /// <summary>
        /// 显示对白。
        /// 用途：刷新对白框文本并进入等待继续状态，保证场景播放节奏可控。
        /// </summary>
        public void ShowDialogue(string speakerName, string dialogueContent)
        {
            if (!EnsureInitialized())
            {
                return;
            }

            speakerText.text = string.IsNullOrWhiteSpace(speakerName) ? "旁白" : speakerName.Trim();
            currentDialogueFullText = string.IsNullOrWhiteSpace(dialogueContent) ? "..." : dialogueContent;
            StopDialogueTypewriter();
            dialogueText.text = string.Empty;
            // 对白现在只负责刷新显示内容，不再自动占用推进输入。
            waitingForAdvance = false;
            advanceRequested = false;
            SetDialogueVisible(true);
            dialogueTypewriterCoroutine = StartCoroutine(PlayDialogueTypewriter());
            SetStatus("点击任意位置、空格或回车继续，按 Esc 返回编辑。");
        }

        /// <summary>
        /// 等待玩家继续。
        /// 用途：对白显示后挂起执行器协程，直到玩家主动推进剧情。
        /// </summary>
        public IEnumerator WaitForAdvance()
        {
            while (waitingForAdvance && !advanceRequested)
            {
                yield return null;
            }

            waitingForAdvance = false;
            advanceRequested = false;
        }

        /// <summary>
        /// 等待玩家继续并刷新当前推进提示。
        /// 用途：给切换场景、调用场景、结束游戏和分支选择这类场景相关节点提供明确的提示文案。
        /// </summary>
        public IEnumerator WaitForAdvance(string promptMessage)
        {
            waitingForAdvance = true;
            advanceRequested = false;

            if (!string.IsNullOrWhiteSpace(promptMessage))
            {
                SetStatus(promptMessage);
            }

            yield return WaitForAdvance();
        }

        /// <summary>
        /// 显示分支选择并等待回调。
        /// 用途：把配置好的分支选项渲染为固定模板克隆项，供执行器继续处理跳转逻辑。
        /// </summary>
        public IEnumerator ShowChoices(BranchOption[] options, Action<int> onSelected)
        {
            if (!EnsureInitialized())
            {
                onSelected?.Invoke(-1);
                yield break;
            }

            ClearChoices();
            waitingForChoice = true;
            choicePanelRoot.gameObject.SetActive(true);
            SetDialogueVisible(false);
            SetStatus("请选择分支，按 Esc 返回编辑。");

            if (options == null || options.Length == 0)
            {
                waitingForChoice = false;
                onSelected?.Invoke(-1);
                yield break;
            }

            for (int i = 0; i < options.Length; i++)
            {
                BranchOption option = options[i];
                Button optionButton = Instantiate(choiceButtonTemplate, choiceListContent);
                optionButton.gameObject.name = $"ChoiceButton_{i}";
                optionButton.gameObject.SetActive(true);
                optionButton.onClick.RemoveAllListeners();

                int optionIndex = i;
                optionButton.onClick.AddListener(() =>
                {
                    if (!waitingForChoice)
                    {
                        return;
                    }

                    waitingForChoice = false;
                    choicePanelRoot.gameObject.SetActive(false);
                    onSelected?.Invoke(optionIndex);
                });

                Text label = optionButton.GetComponentInChildren<Text>(true);
                if (label != null)
                {
                    label.text = option != null && !string.IsNullOrWhiteSpace(option.optionText)
                        ? option.optionText.Trim()
                        : $"未命名选项 {i + 1}";
                }
            }

            while (waitingForChoice)
            {
                yield return null;
            }
        }

        /// <summary>
        /// 播放 BGM。
        /// 用途：在场景准备阶段切换背景音乐，并在后续场景沿用单一音频源。
        /// </summary>
        public IEnumerator PlayBgm(string storedPath, string projectRootPath)
        {
            if (!EnsureInitialized())
            {
                yield break;
            }

            if (string.IsNullOrWhiteSpace(storedPath))
            {
                ReleaseLoadedAudio();
                SetStatus("当前场景未设置背景音乐。");
                yield break;
            }

            string absolutePath = SpritePreviewer.ResolveStoredAssetAbsolutePath(storedPath, projectRootPath);
            if (!FileManager.Exists(absolutePath))
            {
                SetStatus($"背景音乐文件不存在：{absolutePath}", true);
                yield break;
            }

            ReleaseLoadedAudio();

            using (UnityWebRequest request =
                   UnityWebRequestMultimedia.GetAudioClip($"file:///{absolutePath.Replace("\\", "/")}", AudioType.UNKNOWN))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    SetStatus($"背景音乐加载失败：{request.error}", true);
                    yield break;
                }

                bgmClip = DownloadHandlerAudioClip.GetContent(request);
            }

            if (bgmClip == null)
            {
                SetStatus("背景音乐音频片段为空，无法播放。", true);
                yield break;
            }

            bgmAudioSource.clip = bgmClip;
            bgmAudioSource.loop = true;
            bgmAudioSource.Play();
            SetStatus($"背景音乐已播放：{Path.GetFileName(storedPath)}");
        }

        /// <summary>
        /// 隐藏指定运行时 UI 元素。
        /// 用途：给执行上下文提供统一清理入口，避免各执行器直接操作场景节点。
        /// </summary>
        public void HideElement(UIElementType elementType)
        {
            if (!EnsureInitialized())
            {
                return;
            }

            switch (elementType)
            {
                case UIElementType.Background:
                    backgroundImage.sprite = null;
                    backgroundImage.color = new Color(1f, 1f, 1f, 0f);
                    ReleaseSprite(ref backgroundTexture, ref backgroundSprite);
                    break;

                case UIElementType.Portrait:
                    portraitImage.sprite = null;
                    portraitImage.color = new Color(1f, 1f, 1f, 0f);
                    ReleaseSprite(ref portraitTexture, ref portraitSprite);
                    break;

                case UIElementType.Dialogue:
                    ClearDialogue();
                    break;

                case UIElementType.BranchChoice:
                    ClearChoices();
                    break;

                case UIElementType.CornerPortrait:
                    cornerPortraitImage.sprite = null;
                    cornerPortraitImage.color = new Color(1f, 1f, 1f, 0f);
                    ReleaseSprite(ref cornerPortraitTexture, ref cornerPortraitSprite);
                    break;
            }
        }

        /// <summary>
        /// 清理推进输入状态。
        /// 用途：对白等即时显示型功能刷新后，主动清掉遗留的推进状态，避免后续场景相关节点误吃输入。
        /// </summary>
        public void ResetAdvanceState()
        {
            waitingForAdvance = false;
            advanceRequested = false;
        }

        /// <summary>
        /// 刷新运行时状态栏文案。
        /// 用途：让执行管理层也能把预览提示和错误直接显示到播放器面板，而不是只写入 Console。
        /// </summary>
        public void ShowStatusMessage(string message, bool isError = false)
        {
            if (!EnsureInitialized())
            {
                return;
            }

            SetStatus(message, isError);
        }

        /// <summary>
        /// 设置对白打字机速度。
        /// 用途：为后续“设置”面板或项目级阅读偏好提供统一入口，并把结果持久化到工具配置。
        /// 约束：速度会被限制在可读范围内，避免传入过小或过大的值破坏体验。
        /// </summary>
        public void SetDialogueTypingSpeed(float charactersPerSecond)
        {
            ApplyDialogueTypingSpeed(charactersPerSecond);
            SaveRuntimeReaderSettings();
        }

        /// <summary>
        /// 获取当前对白打字机速度。
        /// 用途：方便后续设置面板读取当前速度并回显。
        /// </summary>
        public float GetDialogueTypingSpeed()
        {
            return dialogueCharactersPerSecond;
        }

        /// <summary>
        /// 设置全局音量。
        /// 用途：立即更新当前运行时与资源预览的整体音量，并写回工具配置。
        /// </summary>
        public void SetMasterVolume(float volume)
        {
            ApplyMasterVolume(volume);
            SaveRuntimeReaderSettings();
        }

        /// <summary>
        /// 获取全局音量。
        /// 用途：供设置菜单回显当前音量百分比。
        /// </summary>
        public float GetMasterVolume()
        {
            return masterVolume;
        }

        /// <summary>
        /// 设置对白字号。
        /// 用途：立即更新对白框阅读字号，并写回工具配置。
        /// </summary>
        public void SetDialogueFontSize(int fontSize)
        {
            ApplyDialogueFontSize(fontSize);
            SaveRuntimeReaderSettings();
        }

        /// <summary>
        /// 获取对白字号。
        /// 用途：供设置菜单回显当前文字大小。
        /// </summary>
        public int GetDialogueFontSize()
        {
            return dialogueFontSize;
        }

        /// <summary>
        /// 显示项目开始菜单。
        /// 用途：复用运行时播放器的固定对白框和选项按钮，承接“开始游戏 / 读取游戏 / 设置 / 退出”主菜单。
        /// 约束：这里只负责菜单界面和按钮回调，不直接解析场景配置。
        /// </summary>
        public void ShowProjectStartMenu(
            ProjectConfig projectConfig,
            Action onStartGame,
            Action onLoadGame = null,
            Action onOpenSettings = null,
            Action onExitMenu = null,
            RuntimeExitDestination exitDestination = RuntimeExitDestination.ProjectWorkspace)
        {
            if (!EnsureInitialized())
            {
                return;
            }

            currentMenuProjectConfig = projectConfig;
            currentMenuStartGameAction = onStartGame;
            currentMenuLoadGameAction = onLoadGame;
            currentMenuOpenSettingsAction = onOpenSettings;
            currentMenuExitAction = onExitMenu;
            currentMenuExitDestination = exitDestination;

            EnterProjectMenuShell();
            BuildProjectStartMenuView();
        }

        /// <summary>
        /// 关闭项目开始菜单。
        /// 用途：按菜单入口配置返回首页或项目工作区，避免主菜单状态残留到后续场景播放。
        /// </summary>
        public void HideProjectStartMenu()
        {
            CloseProjectStartMenu(true);
        }

        /// <summary>
        /// 关闭项目开始菜单但不立刻恢复返回目标。
        /// 用途：供“开始游戏/读取游戏”从菜单平滑切换到正式播放，避免先闪回首页或工作区再进入预览。
        /// </summary>
        public void DismissProjectStartMenuForPlayback()
        {
            CloseProjectStartMenu(false);
        }

        /// <summary>
        /// 用途：统一收口开始菜单关闭流程，按需决定是恢复返回目标还是仅为进入正式播放做过渡清理。
        /// 约束：开始游戏和读取游戏切换到播放时不能恢复返回目标，否则会先闪回首页或工作区。
        /// </summary>
        private void CloseProjectStartMenu(bool restoreReturnDestination)
        {
            if (!EnsureInitialized())
            {
                return;
            }

            // 开始菜单关闭后要先记住本次入口要求的返回目标，再清理菜单上下文；
            // 否则 ClearProjectMenuCallbacks 会把返回目标重置成项目工作区，导致首页入口无法正确回到首页。
            RuntimeExitDestination exitDestination = currentMenuExitDestination;
            isProjectStartMenuActive = false;
            isProjectSettingsMenuActive = false;
            runtimePlayerRoot.gameObject.SetActive(false);
            ClearRuntimePresentationState();
            ClearProjectMenuCallbacks();

            if (restoreReturnDestination)
            {
                ApplyExitDestination(exitDestination);
            }
        }

        /// <summary>
        /// 用途：切入项目主菜单共用的运行时外壳，只处理显隐和背景，不负责具体页面按钮。
        /// 约束：重复进入主菜单时不重复缓存编辑区显隐状态，避免覆盖首次进入前的真实状态。
        /// </summary>
        private void EnterProjectMenuShell()
        {
            EnsureEditorWorkspaceVisibilityCached();

            isProjectStartMenuActive = true;
            isProjectSettingsMenuActive = false;
            isPlaybackActive = false;
            waitingForAdvance = false;
            advanceRequested = false;
            waitingForChoice = false;
            ClearRuntimePresentationState();

            backgroundImage.sprite = null;
            backgroundImage.color = new Color(0.08f, 0.09f, 0.12f, 1f);
            portraitImage.sprite = null;
            portraitImage.color = new Color(1f, 1f, 1f, 0f);
            cornerPortraitImage.sprite = null;
            cornerPortraitImage.color = new Color(1f, 1f, 1f, 0f);

            runtimePlayerRoot.gameObject.SetActive(true);
            runtimePlayerRoot.SetAsLastSibling();
            SetEditorWorkspaceVisible(false);
        }

        /// <summary>
        /// 用途：渲染项目开始菜单首页。
        /// 影响：从设置页返回时会直接复用这里重建主菜单内容。
        /// </summary>
        private void BuildProjectStartMenuView()
        {
            isProjectSettingsMenuActive = false;
            speakerText.text = string.IsNullOrWhiteSpace(currentMenuProjectConfig?.projectName)
                ? "开始游戏"
                : currentMenuProjectConfig.projectName.Trim();
            currentDialogueFullText = BuildProjectStartMenuDescription(currentMenuProjectConfig);
            dialogueText.text = currentDialogueFullText;
            SetDialogueVisible(true);
            BuildProjectStartMenuButtons(
                currentMenuStartGameAction,
                currentMenuLoadGameAction,
                currentMenuOpenSettingsAction,
                currentMenuExitAction);
            SetStatus("请选择操作，按 Esc 返回上一级。");
        }

        /// <summary>
        /// 用途：渲染设置子菜单，并让三个设置项在同一界面内即时调整和保存。
        /// 约束：设置页继续复用主菜单对白框和按钮模板，不新增独立场景节点。
        /// </summary>
        private void ShowProjectSettingsMenu()
        {
            isProjectSettingsMenuActive = true;
            speakerText.text = "设置";
            currentDialogueFullText = BuildProjectSettingsDescription();
            dialogueText.text = currentDialogueFullText;
            SetDialogueVisible(true);
            BuildProjectSettingsButtons();
            SetStatus("设置会立即保存，按 Esc 返回主菜单。");
        }

        private bool EnsureInitialized()
        {
            if (initialized)
            {
                return true;
            }

            runtimePlayerRoot = RequireChild<RectTransform>("WorkspaceRoot/RuntimePlayerRoot");
            backgroundImage = RequireChild<Image>("WorkspaceRoot/RuntimePlayerRoot/BackgroundImage");
            portraitImage = RequireChild<Image>("WorkspaceRoot/RuntimePlayerRoot/PortraitRoot/PortraitImage");
            cornerPortraitImage = RequireChild<Image>("WorkspaceRoot/RuntimePlayerRoot/CornerPortraitRoot/CornerPortraitImage");
            speakerText = RequireChild<Text>("WorkspaceRoot/RuntimePlayerRoot/DialoguePanel/SpeakerText");
            dialogueText = RequireChild<Text>("WorkspaceRoot/RuntimePlayerRoot/DialoguePanel/DialogueText");
            playerStatusText = RequireChild<Text>("WorkspaceRoot/RuntimePlayerRoot/PlayerStatusText");
            choicePanelRoot = RequireChild<RectTransform>("WorkspaceRoot/RuntimePlayerRoot/ChoicePanel");
            choiceListContent = RequireChild<RectTransform>("WorkspaceRoot/RuntimePlayerRoot/ChoicePanel/ChoiceListContent");
            choiceButtonTemplate = RequireChild<Button>("WorkspaceRoot/RuntimePlayerRoot/ChoicePanel/ChoiceListContent/ChoiceButtonTemplate");

            browserRootObject = TryFindGameObject("ProjectBrowserRoot");
            workspaceRootObject = TryFindGameObject("WorkspaceRoot");
            workspaceTitleObject = TryFindGameObject("WorkspaceRoot/WorkspaceTitleText");
            workspaceInfoObject = TryFindGameObject("WorkspaceRoot/WorkspaceInfoText");
            sceneManagementObject = TryFindGameObject("WorkspaceRoot/SceneManagementRoot");
            characterManagementObject = TryFindGameObject("WorkspaceRoot/CharacterManagementRoot");
            returnToBrowserButtonObject = TryFindGameObject("WorkspaceRoot/ReturnToBrowserButton");

            choiceButtonTemplate.gameObject.SetActive(false);
            runtimePlayerRoot.gameObject.SetActive(false);
            SetDialogueVisible(false);
            choicePanelRoot.gameObject.SetActive(false);
            ConfigureRuntimeLayout();

            bgmAudioSource = GetComponent<AudioSource>();
            if (bgmAudioSource == null)
            {
                bgmAudioSource = gameObject.AddComponent<AudioSource>();
            }

            ApplyStoredRuntimeReaderSettings();
            initialized = true;
            return true;
        }

        private void SetEditorWorkspaceVisible(bool visible)
        {
            if (visible)
            {
                RestoreEditorWorkspaceVisibility();
                return;
            }

            SetObjectActive(workspaceTitleObject, false);
            SetObjectActive(workspaceInfoObject, false);
            SetObjectActive(sceneManagementObject, false);
            SetObjectActive(characterManagementObject, false);
            SetObjectActive(returnToBrowserButtonObject, false);
        }

        /// <summary>
        /// 统一配置固定运行时节点的布局和基础样式。
        /// 用途：节点由场景预置存在，但具体尺寸、锚点和默认视觉在脚本内集中收口，减少场景手调回归风险。
        /// </summary>
        private void ConfigureRuntimeLayout()
        {
            LayoutElement runtimeRootLayoutElement = runtimePlayerRoot.GetComponent<LayoutElement>()
                                                     ?? runtimePlayerRoot.gameObject.AddComponent<LayoutElement>();
            // RuntimePlayerRoot 需要脱离 WorkspaceRoot 的纵向布局驱动，否则会被压成普通列表项而无法铺满画布。
            runtimeRootLayoutElement.ignoreLayout = true;
            runtimeRootLayoutElement.minWidth = -1f;
            runtimeRootLayoutElement.minHeight = -1f;
            runtimeRootLayoutElement.preferredWidth = -1f;
            runtimeRootLayoutElement.preferredHeight = -1f;
            runtimeRootLayoutElement.flexibleWidth = -1f;
            runtimeRootLayoutElement.flexibleHeight = -1f;

            ConfigureStretchRect(runtimePlayerRoot, Vector2.zero, Vector2.zero);
            ConfigureImage(backgroundImage, new Color(0.1f, 0.1f, 0.12f, 1f), preserveAspect: false, raycastTarget: false);
            ConfigureStretchRect(backgroundImage.rectTransform, Vector2.zero, Vector2.zero);

            ConfigureStretchRect(GetRectTransform(portraitImage.transform.parent), Vector2.zero, Vector2.zero);
            ConfigureRect(portraitImage.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 40f), new Vector2(720f, 920f));
            ConfigureImage(portraitImage, new Color(1f, 1f, 1f, 0f), preserveAspect: true, raycastTarget: false);

            ConfigureStretchRect(GetRectTransform(cornerPortraitImage.transform.parent), Vector2.zero, Vector2.zero);
            ConfigureRect(cornerPortraitImage.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-32f, 32f), new Vector2(240f, 240f));
            ConfigureImage(cornerPortraitImage, new Color(1f, 1f, 1f, 0f), preserveAspect: true, raycastTarget: false);

            Image dialoguePanelImage = speakerText.transform.parent.GetComponent<Image>();
            RectTransform dialoguePanelRect = GetRectTransform(speakerText.transform.parent);
            ConfigureRect(dialoguePanelRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 32f), new Vector2(-128f, 220f));
            ConfigureImage(dialoguePanelImage, new Color(0.06f, 0.08f, 0.12f, 0.92f), preserveAspect: false, raycastTarget: false);

            ConfigureRect(speakerText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f, -22f), new Vector2(280f, 42f));
            ConfigureText(speakerText, 26, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.98f, 0.86f, 0.53f, 1f));
            speakerText.text = string.Empty;

            ConfigureRect(dialogueText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -18f), new Vector2(-56f, -88f));
            ConfigureText(dialogueText, 28, FontStyle.Normal, TextAnchor.UpperLeft, Color.white);
            dialogueText.horizontalOverflow = HorizontalWrapMode.Wrap;
            dialogueText.verticalOverflow = VerticalWrapMode.Truncate;
            dialogueText.text = string.Empty;

            ConfigureRect(choicePanelRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(760f, 360f));
            ConfigureImage(choicePanelRoot.GetComponent<Image>(), new Color(0.06f, 0.08f, 0.12f, 0.95f), preserveAspect: false,
                raycastTarget: true);

            ConfigureStretchRect(choiceListContent, new Vector2(24f, 24f), new Vector2(-24f, -24f));
            VerticalLayoutGroup verticalLayoutGroup = choiceListContent.GetComponent<VerticalLayoutGroup>();
            if (verticalLayoutGroup != null)
            {
                verticalLayoutGroup.spacing = 12f;
                verticalLayoutGroup.childAlignment = TextAnchor.UpperCenter;
                verticalLayoutGroup.childControlHeight = false;
                verticalLayoutGroup.childControlWidth = true;
                verticalLayoutGroup.childForceExpandHeight = false;
                verticalLayoutGroup.childForceExpandWidth = true;
                verticalLayoutGroup.padding = new RectOffset(0, 0, 0, 0);
            }

            ContentSizeFitter contentSizeFitter = choiceListContent.GetComponent<ContentSizeFitter>();
            if (contentSizeFitter != null)
            {
                contentSizeFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                contentSizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }

            RectTransform choiceButtonRect = GetRectTransform(choiceButtonTemplate.transform);
            ConfigureRect(choiceButtonRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(0f, 72f));
            ConfigureImage(choiceButtonTemplate.GetComponent<Image>(), new Color(0.18f, 0.3f, 0.48f, 1f), preserveAspect: false,
                raycastTarget: true);
            choiceButtonTemplate.transition = Selectable.Transition.ColorTint;

            LayoutElement layoutElement = choiceButtonTemplate.GetComponent<LayoutElement>();
            if (layoutElement != null)
            {
                layoutElement.preferredHeight = 72f;
                layoutElement.minHeight = 72f;
                layoutElement.flexibleWidth = 1f;
            }

            Text choiceLabelText = choiceButtonTemplate.GetComponentInChildren<Text>(true);
            if (choiceLabelText != null)
            {
                ConfigureStretchRect(choiceLabelText.rectTransform, new Vector2(18f, 10f), new Vector2(-18f, -10f));
                ConfigureText(choiceLabelText, 24, FontStyle.Normal, TextAnchor.MiddleCenter, Color.white);
                choiceLabelText.text = "分支选项";
            }

            ConfigureRect(playerStatusText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -24f), new Vector2(-64f, 36f));
            ConfigureText(playerStatusText, 18, FontStyle.Normal, TextAnchor.MiddleLeft, new Color(0.95f, 0.81f, 0.41f, 1f));
            playerStatusText.text = string.Empty;
            NormalizeRuntimeLayerOrder();
        }

        /// <summary>
        /// 统一修正运行时播放器关键层级顺序。
        /// 用途：确保角落头像层显示在对白面板之上，同时仍低于分支选择和状态提示层。
        /// 约束：这里只调整同一父节点下的 sibling 顺序，不改动任何布局参数。
        /// 影响：`CornerPortraitRoot` 不会再被 `DialoguePanel` 遮住。
        /// </summary>
        private void NormalizeRuntimeLayerOrder()
        {
            if (runtimePlayerRoot == null)
            {
                return;
            }

            Transform backgroundTransform = backgroundImage != null ? backgroundImage.transform : null;
            Transform portraitRootTransform = portraitImage != null ? portraitImage.transform.parent : null;
            Transform dialoguePanelTransform = speakerText != null ? speakerText.transform.parent : null;
            Transform cornerPortraitRootTransform = cornerPortraitImage != null ? cornerPortraitImage.transform.parent : null;
            Transform choicePanelTransform = choicePanelRoot;
            Transform statusTextTransform = playerStatusText != null ? playerStatusText.transform : null;

            SetRuntimeLayerSiblingIndex(backgroundTransform, 0);
            SetRuntimeLayerSiblingIndex(portraitRootTransform, 1);
            SetRuntimeLayerSiblingIndex(dialoguePanelTransform, 2);
            SetRuntimeLayerSiblingIndex(cornerPortraitRootTransform, 3);
            SetRuntimeLayerSiblingIndex(choicePanelTransform, 4);
            SetRuntimeLayerSiblingIndex(statusTextTransform, 5);
        }

        /// <summary>
        /// 用途：为运行时层级排序提供统一的安全设置入口，避免空节点时抛异常。
        /// </summary>
        private void SetRuntimeLayerSiblingIndex(Transform target, int siblingIndex)
        {
            if (target == null || target.parent != runtimePlayerRoot)
            {
                return;
            }

            target.SetSiblingIndex(Mathf.Clamp(siblingIndex, 0, runtimePlayerRoot.childCount - 1));
        }

        /// <summary>
        /// 构建项目开始菜单按钮。
        /// 用途：把主菜单的四个固定动作统一映射到现有分支按钮模板，避免新增一套独立菜单 UI。
        /// 约束：当前“开始游戏”和“设置”会真正生效，其余按钮继续保留扩展占位。
        /// </summary>
        private void BuildProjectStartMenuButtons(
            Action onStartGame,
            Action onLoadGame,
            Action onOpenSettings,
            Action onExitMenu)
        {
            ClearChoices();
            choicePanelRoot.gameObject.SetActive(true);

            CreateMenuButton("开始游戏", () =>
            {
                onStartGame?.Invoke();
            });

            CreateMenuButton("读取游戏", () =>
            {
                SetStatus("正在读取自动存档...");
                onLoadGame?.Invoke();
            });

            CreateMenuButton("设置", () =>
            {
                onOpenSettings?.Invoke();
                ShowProjectSettingsMenu();
            });

            CreateMenuButton("退出", () =>
            {
                HideProjectStartMenu();
                onExitMenu?.Invoke();
            });
        }

        /// <summary>
        /// 创建项目开始菜单按钮。
        /// 用途：统一复用运行时选项按钮模板，保持开始菜单和分支选项视觉一致。
        /// </summary>
        private void CreateMenuButton(string label, Action onClick)
        {
            Button menuButton = Instantiate(choiceButtonTemplate, choiceListContent);
            menuButton.gameObject.name = $"StartMenuButton_{label}";
            menuButton.gameObject.SetActive(true);
            menuButton.onClick.RemoveAllListeners();
            menuButton.onClick.AddListener(() => onClick?.Invoke());

            Text buttonLabel = menuButton.GetComponentInChildren<Text>(true);
            if (buttonLabel != null)
            {
                buttonLabel.text = label ?? string.Empty;
            }
        }

        /// <summary>
        /// 生成项目开始菜单说明文本。
        /// 用途：把项目名、作者和分辨率信息集中显示到对白框，减少额外新增说明节点。
        /// </summary>
        private static string BuildProjectStartMenuDescription(ProjectConfig projectConfig)
        {
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("请选择要进入的功能。");

            if (projectConfig != null)
            {
                builder.Append("作者：")
                    .AppendLine(string.IsNullOrWhiteSpace(projectConfig.authorName) ? "未命名作者" : projectConfig.authorName.Trim());
                builder.Append("分辨率：")
                    .AppendLine(projectConfig.GetDisplayResolution());
            }

            builder.Append("“开始游戏”和“设置”已接通，其他按钮预留给后续功能扩展。");
            builder.AppendLine();
            builder.Append("“读取游戏”会从最近一次自动存档继续。");
            return builder.ToString();
        }

        /// <summary>
        /// 生成设置页说明文本。
        /// 用途：把当前文本速度、音量和字号集中显示在对白框，方便创作者直观看到实时效果。
        /// </summary>
        private string BuildProjectSettingsDescription()
        {
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("调整后会立即生效，并自动保存到工具配置。");
            builder.Append("文本速度：")
                .Append(Mathf.RoundToInt(dialogueCharactersPerSecond))
                .AppendLine(" 字/秒");
            builder.Append("音量大小：")
                .Append(Mathf.RoundToInt(masterVolume * 100f))
                .AppendLine("%");
            builder.Append("文字大小：")
                .Append(dialogueFontSize)
                .AppendLine(" px");
            builder.Append("点击下方按钮调整，按 Esc 或“返回”回到主菜单。");
            return builder.ToString();
        }

        /// <summary>
        /// 构建设置页按钮。
        /// 用途：通过固定按钮模板提供三个设置项的加减控制和返回入口。
        /// </summary>
        private void BuildProjectSettingsButtons()
        {
            ClearChoices();
            choicePanelRoot.gameObject.SetActive(true);

            CreateMenuButton("文本速度 -", () =>
            {
                SetDialogueTypingSpeed(dialogueCharactersPerSecond - DialogueCharactersPerSecondStep);
                ShowProjectSettingsMenu();
            });
            CreateMenuButton("文本速度 +", () =>
            {
                SetDialogueTypingSpeed(dialogueCharactersPerSecond + DialogueCharactersPerSecondStep);
                ShowProjectSettingsMenu();
            });
            CreateMenuButton("音量 -", () =>
            {
                SetMasterVolume(masterVolume - MasterVolumeStep);
                ShowProjectSettingsMenu();
            });
            CreateMenuButton("音量 +", () =>
            {
                SetMasterVolume(masterVolume + MasterVolumeStep);
                ShowProjectSettingsMenu();
            });
            CreateMenuButton("文字大小 -", () =>
            {
                SetDialogueFontSize(dialogueFontSize - DialogueFontSizeStep);
                ShowProjectSettingsMenu();
            });
            CreateMenuButton("文字大小 +", () =>
            {
                SetDialogueFontSize(dialogueFontSize + DialogueFontSizeStep);
                ShowProjectSettingsMenu();
            });
            CreateMenuButton("返回", BuildProjectStartMenuView);
        }

        /// <summary>
        /// 用途：从工具配置读取运行时阅读设置，并在播放器初始化时立即应用。
        /// </summary>
        private void ApplyStoredRuntimeReaderSettings()
        {
            ToolsConfig toolsConfig = ToolsConfig.Load();
            ApplyDialogueTypingSpeed(toolsConfig.GetDialogueCharactersPerSecond());
            ApplyMasterVolume(toolsConfig.GetMasterVolume());
            ApplyDialogueFontSize(toolsConfig.GetDialogueFontSize());
        }

        /// <summary>
        /// 用途：把当前阅读设置统一写回工具配置，保证重启工具后仍能恢复。
        /// </summary>
        private void SaveRuntimeReaderSettings()
        {
            ToolsConfig toolsConfig = ToolsConfig.Load();
            toolsConfig.SetDialogueCharactersPerSecond(dialogueCharactersPerSecond);
            toolsConfig.SetMasterVolume(masterVolume);
            toolsConfig.SetDialogueFontSize(dialogueFontSize);
            toolsConfig.Save();
        }

        /// <summary>
        /// 用途：应用对白打字机速度，不直接触发配置写盘，便于初始化和批量更新复用。
        /// </summary>
        private void ApplyDialogueTypingSpeed(float charactersPerSecond)
        {
            dialogueCharactersPerSecond = Mathf.Clamp(
                charactersPerSecond,
                MinimumDialogueCharactersPerSecond,
                MaximumDialogueCharactersPerSecond);
        }

        /// <summary>
        /// 用途：应用全局音量，不直接触发配置写盘，便于初始化和设置页即时更新复用。
        /// </summary>
        private void ApplyMasterVolume(float volume)
        {
            masterVolume = Mathf.Clamp01(volume);
            AudioListener.volume = masterVolume;
        }

        /// <summary>
        /// 用途：应用对白字号，并立刻刷新当前对白框显示效果。
        /// 约束：这里只调整对白正文文本，避免一次改动影响过多运行时样式节点。
        /// </summary>
        private void ApplyDialogueFontSize(int fontSize)
        {
            dialogueFontSize = Mathf.Clamp(fontSize, MinimumDialogueFontSize, MaximumDialogueFontSize);
            if (dialogueText != null)
            {
                dialogueText.fontSize = dialogueFontSize;
            }
        }

        /// <summary>
        /// 播放对白打字机效果。
        /// 用途：按当前速度逐步填充对白文本，保持对白出现更接近视觉小说阅读体验。
        /// </summary>
        private IEnumerator PlayDialogueTypewriter()
        {
            isDialogueTyping = true;
            dialogueText.text = string.Empty;

            if (string.IsNullOrEmpty(currentDialogueFullText))
            {
                CompleteDialogueTypewriter();
                yield break;
            }

            float secondsPerCharacter = 1f / dialogueCharactersPerSecond;
            for (int i = 1; i <= currentDialogueFullText.Length; i++)
            {
                dialogueText.text = currentDialogueFullText.Substring(0, i);
                if (i < currentDialogueFullText.Length)
                {
                    yield return new WaitForSecondsRealtime(secondsPerCharacter);
                }
            }

            CompleteDialogueTypewriter();
        }

        /// <summary>
        /// 立刻补全文字。
        /// 用途：玩家在打字机过程中再次点击时，直接把当前对白显示完整。
        /// </summary>
        private void CompleteDialogueTypewriterImmediately()
        {
            StopDialogueTypewriter();
            CompleteDialogueTypewriter();
        }

        /// <summary>
        /// 结束对白打字机效果。
        /// 用途：统一把最终完整文本写回对白框，并清理运行中的打字机状态。
        /// </summary>
        private void CompleteDialogueTypewriter()
        {
            dialogueTypewriterCoroutine = null;
            isDialogueTyping = false;
            dialogueText.text = currentDialogueFullText ?? string.Empty;
        }

        /// <summary>
        /// 停止对白打字机效果。
        /// 用途：在切场景、关闭菜单或销毁组件时及时停止协程，避免旧对白继续写入新界面。
        /// </summary>
        private void StopDialogueTypewriter()
        {
            if (dialogueTypewriterCoroutine != null)
            {
                StopCoroutine(dialogueTypewriterCoroutine);
                dialogueTypewriterCoroutine = null;
            }

            isDialogueTyping = false;
        }

        private void SetDialogueVisible(bool visible)
        {
            if (speakerText == null || dialogueText == null)
            {
                return;
            }

            speakerText.transform.parent.gameObject.SetActive(visible);
        }

        private void ClearDialogue()
        {
            StopDialogueTypewriter();
            waitingForAdvance = false;
            advanceRequested = false;
            currentDialogueFullText = string.Empty;
            speakerText.text = string.Empty;
            dialogueText.text = string.Empty;
            SetDialogueVisible(false);
        }

        /// <summary>
        /// 用途：统一清理当前运行时会话遗留的对白、分支、音频、贴图和状态文案，避免下一次进入时看到旧界面。
        /// 影响：Esc 退出预览、关闭开始菜单和重新开始预览都会复用这套清理逻辑。
        /// </summary>
        private void ClearRuntimePresentationState()
        {
            ClearDialogue();
            ClearChoices();
            ReleaseLoadedAudio();
            ResetRuntimeVisualState();
            ReleaseLoadedVisuals();
            SetStatus(string.Empty);
        }

        /// <summary>
        /// 用途：立即把背景、立绘和角落头像节点清空为默认空状态，避免旧图像在重新进入时闪现一帧。
        /// </summary>
        private void ResetRuntimeVisualState()
        {
            if (backgroundImage != null)
            {
                backgroundImage.sprite = null;
                backgroundImage.color = new Color(1f, 1f, 1f, 0f);
            }

            if (portraitImage != null)
            {
                portraitImage.sprite = null;
                portraitImage.color = new Color(1f, 1f, 1f, 0f);
            }

            if (cornerPortraitImage != null)
            {
                cornerPortraitImage.sprite = null;
                cornerPortraitImage.color = new Color(1f, 1f, 1f, 0f);
                cornerPortraitImage.rectTransform.localScale = Vector3.one;
            }
        }

        private void ClearChoices()
        {
            waitingForChoice = false;
            if (choicePanelRoot != null)
            {
                choicePanelRoot.gameObject.SetActive(false);
            }

            if (choiceListContent == null || choiceButtonTemplate == null)
            {
                return;
            }

            for (int i = choiceListContent.childCount - 1; i >= 0; i--)
            {
                Transform child = choiceListContent.GetChild(i);
                if (child == choiceButtonTemplate.transform)
                {
                    continue;
                }

                // 先立即隐藏旧按钮，再延迟销毁对象，避免同一帧重新进入时短暂看到上次的分支界面。
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
        }

        /// <summary>
        /// 用途：清空开始菜单缓存的项目与按钮回调，避免开始菜单关闭后仍持有上一次项目上下文。
        /// </summary>
        private void ClearProjectMenuCallbacks()
        {
            currentMenuProjectConfig = null;
            currentMenuStartGameAction = null;
            currentMenuLoadGameAction = null;
            currentMenuOpenSettingsAction = null;
            currentMenuExitAction = null;
            currentMenuExitDestination = RuntimeExitDestination.ProjectWorkspace;
        }

        private void SetStatus(string message, bool isError = false)
        {
            if (playerStatusText == null)
            {
                return;
            }

            playerStatusText.color = isError
                ? new Color(0.96f, 0.45f, 0.45f, 1f)
                : new Color(0.95f, 0.81f, 0.41f, 1f);
            playerStatusText.text = message ?? string.Empty;
        }

        private static string GetDisplaySceneName(SceneConfig sceneConfig)
        {
            if (sceneConfig == null)
            {
                return "未命名场景";
            }

            return string.IsNullOrWhiteSpace(sceneConfig.sceneName)
                ? sceneConfig.sceneId
                : sceneConfig.sceneName;
        }

        private bool TryLoadSpriteFromStoredPath(
            string storedPath,
            string projectRootPath,
            ref Texture2D targetTexture,
            ref Sprite targetSprite,
            out Sprite loadedSprite,
            out string errorMessage)
        {
            loadedSprite = null;
            errorMessage = string.Empty;

            if (!SpritePreviewer.TryLoadThumbnailFromStoredPath(storedPath, projectRootPath, 2048, out Texture2D texture,
                    out errorMessage))
            {
                return false;
            }

            ReleaseSprite(ref targetTexture, ref targetSprite);
            targetTexture = texture;
            targetSprite = Sprite.Create(
                targetTexture,
                new Rect(0f, 0f, targetTexture.width, targetTexture.height),
                new Vector2(0.5f, 0.5f));
            loadedSprite = targetSprite;
            return true;
        }

        private void ReleaseLoadedVisuals()
        {
            ReleaseSprite(ref backgroundTexture, ref backgroundSprite);
            ReleaseSprite(ref portraitTexture, ref portraitSprite);
            ReleaseSprite(ref cornerPortraitTexture, ref cornerPortraitSprite);
        }

        private void ReleaseLoadedAudio()
        {
            if (bgmAudioSource != null)
            {
                bgmAudioSource.Stop();
                bgmAudioSource.clip = null;
            }

            if (bgmClip != null)
            {
                Destroy(bgmClip);
                bgmClip = null;
            }
        }

        private static void ReleaseSprite(ref Texture2D texture, ref Sprite sprite)
        {
            if (sprite != null)
            {
                Destroy(sprite);
                sprite = null;
            }

            if (texture != null)
            {
                Destroy(texture);
                texture = null;
            }
        }

        private static Vector2 ConvertAnchor(CornerAnchor anchor)
        {
            switch (anchor)
            {
                case CornerAnchor.TopLeft:
                    return new Vector2(0f, 1f);
                case CornerAnchor.TopCenter:
                    return new Vector2(0.5f, 1f);
                case CornerAnchor.TopRight:
                    return new Vector2(1f, 1f);
                case CornerAnchor.CenterLeft:
                    return new Vector2(0f, 0.5f);
                case CornerAnchor.Center:
                    return new Vector2(0.5f, 0.5f);
                case CornerAnchor.CenterRight:
                    return new Vector2(1f, 0.5f);
                case CornerAnchor.BottomLeft:
                    return new Vector2(0f, 0f);
                case CornerAnchor.BottomCenter:
                    return new Vector2(0.5f, 0f);
                case CornerAnchor.BottomRight:
                default:
                    return new Vector2(1f, 0f);
            }
        }

        private static RectTransform GetRectTransform(Transform target)
        {
            return target as RectTransform;
        }

        private static void ConfigureRect(
            RectTransform rectTransform,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPosition,
            Vector2 sizeDelta)
        {
            if (rectTransform == null)
            {
                return;
            }

            rectTransform.anchorMin = anchorMin;
            rectTransform.anchorMax = anchorMax;
            rectTransform.pivot = pivot;
            rectTransform.anchoredPosition = anchoredPosition;
            rectTransform.sizeDelta = sizeDelta;
            rectTransform.localScale = Vector3.one;
            rectTransform.localRotation = Quaternion.identity;
        }

        private static void ConfigureStretchRect(RectTransform rectTransform, Vector2 offsetMin, Vector2 offsetMax)
        {
            if (rectTransform == null)
            {
                return;
            }

            rectTransform.anchorMin = Vector2.zero;
            rectTransform.anchorMax = Vector2.one;
            rectTransform.pivot = new Vector2(0.5f, 0.5f);
            rectTransform.offsetMin = offsetMin;
            rectTransform.offsetMax = offsetMax;
            rectTransform.localScale = Vector3.one;
            rectTransform.localRotation = Quaternion.identity;
        }

        private static void ConfigureImage(Image image, Color color, bool preserveAspect, bool raycastTarget)
        {
            if (image == null)
            {
                return;
            }

            image.color = color;
            image.preserveAspect = preserveAspect;
            image.raycastTarget = raycastTarget;
        }

        private static void ConfigureText(Text text, int fontSize, FontStyle fontStyle, TextAnchor anchor, Color color)
        {
            if (text == null)
            {
                return;
            }

            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.fontStyle = fontStyle;
            text.alignment = anchor;
            text.color = color;
            text.raycastTarget = false;
            text.supportRichText = false;
        }

        private T RequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            if (target == null)
            {
                throw new InvalidOperationException($"找不到运行时播放器节点: {path}");
            }

            T component = target.GetComponent<T>();
            if (component == null)
            {
                throw new InvalidOperationException($"运行时播放器节点缺少组件 {typeof(T).Name}: {path}");
            }

            return component;
        }

        private GameObject TryFindGameObject(string path)
        {
            Transform target = transform.Find(path);
            return target != null ? target.gameObject : null;
        }

        private static void SetObjectActive(GameObject target, bool active)
        {
            if (target != null)
            {
                target.SetActive(active);
            }
        }

        /// <summary>
        /// 用途：只在一次运行时会话开始时缓存编辑区显隐状态，避免从开始菜单切到播放时把缓存覆盖成“全隐藏”状态。
        /// </summary>
        private void EnsureEditorWorkspaceVisibilityCached()
        {
            if (hasCachedEditorWorkspaceVisibility)
            {
                return;
            }

            CacheEditorWorkspaceVisibility();
            hasCachedEditorWorkspaceVisibility = true;
        }

        /// <summary>
        /// 用途：按当前会话配置恢复 Esc 退出后的返回目标，并在需要时回到首页浏览器。
        /// 约束：返回首页时同时清理当前已加载项目状态，避免首页下残留“仍处于已打开项目”假象。
        /// </summary>
        private void ApplyExitDestination(RuntimeExitDestination exitDestination)
        {
            RestoreEditorWorkspaceVisibility();

            switch (exitDestination)
            {
                case RuntimeExitDestination.BrowserHome:
                    SetObjectActive(workspaceRootObject, false);
                    SetObjectActive(browserRootObject, true);
                    GetComponent<ProjectLoader>()?.ClearLoadedProject();
                    break;

                case RuntimeExitDestination.ProjectWorkspace:
                default:
                    SetObjectActive(browserRootObject, false);
                    SetObjectActive(workspaceRootObject, true);
                    break;
            }

            hasCachedEditorWorkspaceVisibility = false;
        }

        /// <summary>
        /// 缓存进入预览前的编辑区显隐状态。
        /// 用途：返回编辑态时精确恢复之前可见的面板，避免把本应隐藏的角色面板误打开。
        /// </summary>
        private void CacheEditorWorkspaceVisibility()
        {
            workspaceTitleWasActive = workspaceTitleObject != null && workspaceTitleObject.activeSelf;
            workspaceInfoWasActive = workspaceInfoObject != null && workspaceInfoObject.activeSelf;
            sceneManagementWasActive = sceneManagementObject != null && sceneManagementObject.activeSelf;
            characterManagementWasActive = characterManagementObject != null && characterManagementObject.activeSelf;
            returnToBrowserButtonWasActive = returnToBrowserButtonObject != null && returnToBrowserButtonObject.activeSelf;
        }

        /// <summary>
        /// 恢复进入预览前的编辑区显隐状态。
        /// 用途：确保 Esc 返回后仍停留在原来的场景管理界面，而不是切到角色管理界面。
        /// </summary>
        private void RestoreEditorWorkspaceVisibility()
        {
            SetObjectActive(workspaceTitleObject, workspaceTitleWasActive);
            SetObjectActive(workspaceInfoObject, workspaceInfoWasActive);
            SetObjectActive(sceneManagementObject, sceneManagementWasActive);
            SetObjectActive(characterManagementObject, characterManagementWasActive);
            SetObjectActive(returnToBrowserButtonObject, returnToBrowserButtonWasActive);
        }
    }
}
