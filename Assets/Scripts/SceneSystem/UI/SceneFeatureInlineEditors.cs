#if false
using System;

using System.Collections.Generic;

using SFB;

using UnityEngine;

using UnityEngine.UI;

using VisualNovelTool.Runtime.ResourceManagement;



namespace VisualNovelTool.Runtime.Scenes.UI

{

    /// <summary>

    /// 鍦烘櫙鍔熻兘鍐呰仈缂栬緫鍣ㄦ帴鍙ｃ€?    /// 鐢ㄩ€旓細缁熶竴鎻忚堪鈥滄煇涓€涓満鏅姛鑳藉浣曟瀯寤鸿嚜宸辩殑閰嶇疆 UI鈥濄€?    /// 褰卞搷锛歋ceneListPanel 鍙緷璧栬繖涓娊璞★紝涓嶅啀鐩存帴鑰﹀悎鍏蜂綋鍔熻兘缁嗚妭銆?    /// </summary>

    internal interface ISceneFeatureInlineEditor

    {

        string FeatureId { get; }



        void Build(SceneFeatureInlineEditorContext context);

    }



    /// <summary>

    /// 鍔熻兘椤瑰唴鑱旂紪杈戜笂涓嬫枃銆?    /// 鐢ㄩ€旓細鍚戝姛鑳藉畾涔夌被鏆撮湶淇濆瓨銆侀€夋枃浠躲€佸垱寤烘帶浠剁瓑鑳藉姏銆?    /// 绾︽潫锛氬姛鑳藉畾涔夊彧閫氳繃涓婁笅鏂囪闂閮ㄨ兘鍔涳紝閬垮厤鍙嶅悜渚濊禆闈㈡澘瀹炵幇銆?    /// </summary>

    internal sealed class SceneFeatureInlineEditorContext

    {

        private readonly Func<string, bool, bool> persistSceneConfig;

        private readonly Action<ExtensionFilter[], string, Action<string>, string> selectAssetFile;

        private readonly Action<ResourceType, string, Action<string>, string> selectResourceFromLibrary;

        private readonly Func<RectTransform, Font, string, int, Color, Text> createEditorText;



        private readonly Func<RectTransform, Font, string, string, bool, Action<string>, InputField>

            createEditorInputField;



        private readonly Func<RectTransform, RectTransform> createEditorButtonRow;

        private readonly Func<RectTransform, Font, string, Color, Action, Button> createEditorButton;

        private readonly Func<string, string> getDisplayValue;



        public SceneFeatureInlineEditorContext(

            RectTransform editorRoot,

            Font editorFont,

            SceneConfig sceneConfig,

            SceneFeatureConfig featureConfig,

            Func<string, bool, bool> persistSceneConfig,

            Action<ExtensionFilter[], string, Action<string>, string> selectAssetFile,

            Action<ResourceType, string, Action<string>, string> selectResourceFromLibrary,

            Func<RectTransform, Font, string, int, Color, Text> createEditorText,

            Func<RectTransform, Font, string, string, bool, Action<string>, InputField> createEditorInputField,

            Func<RectTransform, RectTransform> createEditorButtonRow,

            Func<RectTransform, Font, string, Color, Action, Button> createEditorButton,

            Func<string, string> getDisplayValue)

        {

            EditorRoot = editorRoot;

            EditorFont = editorFont;

            SceneConfig = sceneConfig;

            FeatureConfig = featureConfig;

            this.persistSceneConfig = persistSceneConfig;

            this.selectAssetFile = selectAssetFile;

            this.selectResourceFromLibrary = selectResourceFromLibrary;

            this.createEditorText = createEditorText;

            this.createEditorInputField = createEditorInputField;

            this.createEditorButtonRow = createEditorButtonRow;

            this.createEditorButton = createEditorButton;

            this.getDisplayValue = getDisplayValue;

        }



        public RectTransform EditorRoot { get; }



        public Font EditorFont { get; }



        public SceneConfig SceneConfig { get; }



        public SceneFeatureConfig FeatureConfig { get; }



        public bool Persist(string successMessage, bool refreshFeatureList)

        {

            return persistSceneConfig?.Invoke(successMessage, refreshFeatureList) ?? false;

        }



        public void SelectAssetFile(

            ExtensionFilter[] filters,

            string currentStoredPath,

            Action<string> assignStoredPath,

            string dialogTitle)

        {

            selectAssetFile?.Invoke(filters, currentStoredPath, assignStoredPath, dialogTitle);

        }



        public void SelectResourceFromLibrary(

            ResourceType resourceType,

            string currentStoredPath,

            Action<string> assignStoredPath,

            string dialogTitle)

        {

            selectResourceFromLibrary?.Invoke(resourceType, currentStoredPath, assignStoredPath, dialogTitle);

        }



        public Text CreateText(string text, int fontSize, Color color)

        {

            return createEditorText.Invoke(EditorRoot, EditorFont, text, fontSize, color);

        }



        public InputField CreateInputField(string placeholder, string value, bool multiLine, Action<string> onEndEdit)

        {

            return createEditorInputField.Invoke(EditorRoot, EditorFont, placeholder, value, multiLine, onEndEdit);

        }



        public RectTransform CreateButtonRow()

        {

            return createEditorButtonRow.Invoke(EditorRoot);

        }



        public Button CreateButton(RectTransform parent, string label, Color backgroundColor, Action onClick)

        {

            return createEditorButton.Invoke(parent, EditorFont, label, backgroundColor, onClick);

        }



        public string GetDisplayValue(string value)

        {

            return getDisplayValue != null ? getDisplayValue.Invoke(value) : value;

        }

    }



    /// <summary>

    /// 鍦烘櫙鍔熻兘瀹氫箟鍩虹被銆?    /// 鐢ㄩ€旓細鎶娾€滃姛鑳藉厓鏁版嵁銆佹寜閽?prefab銆侀粯璁ら厤缃€佸唴鑱旂紪杈戦€昏緫鈥濇敹鎷㈠埌鍗曚釜鍔熻兘绫汇€?    /// 褰卞搷锛氬悗缁柊澧炲姛鑳芥椂锛屼富瑕佸彧闇€鏂板涓€涓畾涔夌被骞舵敞鍐屻€?    /// </summary>

    internal abstract class SceneFeatureDefinition : ISceneFeatureInlineEditor

    {

        // 功能按钮 prefab 统一缓存到内存，减少高频刷新时重复加载 Resources 的开销。

        private static readonly Dictionary<string, Button> ButtonPrefabCache =

            new Dictionary<string, Button>(StringComparer.Ordinal);



        public abstract string FeatureId { get; }



        public abstract string DisplayName { get; }



        public abstract string Description { get; }



        /// <summary>

        /// 鍔熻兘榛樿鎵ц闃舵銆?        /// 鐢ㄩ€旓細鍒涘缓鍔熻兘閰嶇疆鏃跺啓鍏ヨ繍琛屾椂璋冨害闃舵锛岄伩鍏嶆墍鏈夊姛鑳介兘钀藉埌鍚屼竴闃舵銆?        /// </summary>

        public virtual FeatureExecutionPhase DefaultExecutionPhase => FeatureExecutionPhase.Display;



        /// <summary>

        /// 鍔熻兘榛樿鎵ц椤哄簭銆?        /// 鐢ㄩ€旓細鍚岄樁娈靛唴涓哄唴缃姛鑳芥彁渚涚ǔ瀹氬垵濮嬮『搴忋€?        /// </summary>

        public virtual int DefaultExecutionOrder => 0;



        /// <summary>

        /// 鍔熻兘閫夋嫨鎸夐挳 prefab 璺緞銆?        /// 鐢ㄩ€旓細涓衡€滈厤缃満鏅€濊彍鍗曟彁渚涘姛鑳戒笓灞炴寜閽牱寮忋€?        /// </summary>

        public virtual string FeatureOptionButtonPrefabPath => string.Empty;



        /// <summary>

        /// 鍔熻兘鍒楄〃椤?prefab 璺緞銆?        /// 鐢ㄩ€旓細涓哄姛鑳藉垪琛ㄦ彁渚涘姛鑳戒笓灞為」妯℃澘銆?        /// </summary>

        public virtual string FeatureItemPrefabPath => string.Empty;



        /// <summary>

        /// 鍒涘缓榛樿鍔熻兘閰嶇疆銆?        /// 鐢ㄩ€旓細闆嗕腑鐢熸垚鍔熻兘鍒濆鍙傛暟锛岄伩鍏嶉潰鏉垮眰鍙嶅纭紪鐮併€?        /// </summary>

        public virtual SceneFeatureConfig CreateDefaultConfig()

        {

            return new SceneFeatureConfig

            {

                featureId = FeatureId,

                executionPhase = DefaultExecutionPhase,

                executionOrder = DefaultExecutionOrder

            };

        }



        public Button CreateFeatureOptionButton(Button templateButton, RectTransform parent, Action onSelected)

        {

            Button optionButton = InstantiateButton(templateButton, parent, FeatureOptionButtonPrefabPath,

                $"{FeatureId}FeatureOptionButton");

            if (optionButton == null)

            {

                return null;

            }



            ConfigureFeatureOptionButton(optionButton, onSelected);

            return optionButton;

        }



        public Button CreateFeatureItemButton(RectTransform parent, int index)

        {

            Button itemButton = InstantiateRequiredItemButton(parent, $"SceneFeatureItem_{FeatureId}");

            if (itemButton == null)

            {

                return null;

            }



            ConfigureFeatureItemButton(itemButton, index);

            return itemButton;

        }



        public abstract void Build(SceneFeatureInlineEditorContext context);



        protected virtual void ConfigureFeatureOptionButton(Button optionButton, Action onSelected)

        {

            optionButton.gameObject.SetActive(true);

            optionButton.onClick.RemoveAllListeners();

            optionButton.onClick.AddListener(() => onSelected?.Invoke());



            Text label = optionButton.GetComponentInChildren<Text>(true);

            if (label != null)

            {

                label.text = DisplayName;

                label.fontSize = 15;

            }

        }



        protected virtual void ConfigureFeatureItemButton(Button itemButton, int index)

        {

            itemButton.gameObject.SetActive(true);

            itemButton.transition = Selectable.Transition.None;

            itemButton.onClick.RemoveAllListeners();



            Text labelText = itemButton.GetComponentInChildren<Text>(true);

            if (labelText != null)

            {

                RectTransform labelRectTransform = labelText.rectTransform;

                labelRectTransform.anchorMin = new Vector2(0f, 1f);

                labelRectTransform.anchorMax = new Vector2(1f, 1f);

                labelRectTransform.pivot = new Vector2(0.5f, 1f);

                labelRectTransform.anchoredPosition = new Vector2(0f, -10f);

                labelRectTransform.sizeDelta = new Vector2(-24f, 24f);

                labelText.alignment = TextAnchor.MiddleLeft;

                labelText.fontSize = 16;

                labelText.text = $"{index + 1}. {DisplayName}";

            }



            Image background = itemButton.GetComponent<Image>();

            if (background != null)

            {

                background.color = new Color(0.16f, 0.2f, 0.28f, 0.96f);

            }

        }



        private Button InstantiateButton(Button templateButton, RectTransform parent, string prefabPath,

            string objectName)

        {

            if (templateButton == null || parent == null)

            {

                return null;

            }



            Button sourceButton = templateButton;

            if (!string.IsNullOrWhiteSpace(prefabPath))

            {

                Button prefabButton = LoadButtonPrefab(prefabPath);

                if (prefabButton != null)

                {

                    sourceButton = prefabButton;

                }

            }



            Button createdButton = UnityEngine.Object.Instantiate(sourceButton, parent);

            createdButton.gameObject.name = objectName;

            return createdButton;

        }



        /// <summary>

        /// 寮哄埗浠庡姛鑳藉畾涔夊０鏄庣殑 prefab 鍒涘缓鍔熻兘椤广€?        /// 鐢ㄩ€旓細鍔熻兘鍒楄〃褰诲簳鍒囦负娉ㄥ唽寮忕粨鏋勶紝缂哄け prefab 鏃剁洿鎺ユ姤閿欙紝閬垮厤闈欓粯鍥為€€妯℃澘鎺╃洊閰嶇疆闂銆?        /// </summary>

        private Button InstantiateRequiredItemButton(RectTransform parent, string objectName)

        {

            if (parent == null)

            {

                return null;

            }



            if (string.IsNullOrWhiteSpace(FeatureItemPrefabPath))

            {

                Debug.LogError($"Scene feature {FeatureId} is missing FeatureItemPrefabPath and cannot create a feature list item.");

                return null;

            }



            Button prefabButton = LoadButtonPrefab(FeatureItemPrefabPath);

            if (prefabButton == null)

            {

                Debug.LogError($"鍦烘櫙鍔熻兘 {FeatureId} 鐨勫姛鑳介」 prefab 鍔犺浇澶辫触锛歊esources/{FeatureItemPrefabPath}");

                return null;

            }



            Button createdButton = UnityEngine.Object.Instantiate(prefabButton, parent);

            createdButton.gameObject.name = objectName;

            return createdButton;

        }



        /// <summary>

        /// 浠庣紦瀛樺姞杞芥寜閽?prefab銆?        /// 鐢ㄩ€旓細缁熶竴澶嶇敤 Resources.Load 缁撴灉锛岄伩鍏嶅悓涓€璺緞鍦ㄤ竴涓細璇濆唴鍙嶅鏌ヨ銆?        /// </summary>

        private static Button LoadButtonPrefab(string prefabPath)

        {

            if (string.IsNullOrWhiteSpace(prefabPath))

            {

                return null;

            }



            if (ButtonPrefabCache.TryGetValue(prefabPath, out Button cachedPrefab))

            {

                return cachedPrefab;

            }



            Button loadedPrefab = Resources.Load<Button>(prefabPath);

            if (loadedPrefab != null)

            {

                ButtonPrefabCache[prefabPath] = loadedPrefab;

            }



            return loadedPrefab;

        }

    }



    /// <summary>

    /// 鏄剧ず瀵圭櫧鍔熻兘瀹氫箟銆?    /// 鐢ㄩ€旓細缂栬緫瀵圭櫧璇磋瘽鑰呭拰瀵圭櫧鍐呭銆?    /// </summary>

    internal sealed class DialogueSceneFeatureDefinition : SceneFeatureDefinition

    {

        public override string FeatureId => "Dialogue";



        public override string DisplayName => "鏄剧ず瀵圭櫧";



        public override string Description => "Display dialogue speaker and dialogue text by scene config.";



        public override int DefaultExecutionOrder => 30;



        public override string FeatureOptionButtonPrefabPath =>

            "SceneSystem/FeaturePrefabs/Options/DialogueFeatureOptionButton";



        public override string FeatureItemPrefabPath => "SceneSystem/FeaturePrefabs/Items/DialogueSceneFeatureItem";



        public override void Build(SceneFeatureInlineEditorContext context)

        {

            context.CreateText("Speaker", 13, new Color(0.75f, 0.85f, 0.98f, 1f));

            context.CreateInputField("Enter speaker name or leave blank", context.SceneConfig.dialogueSpeakerName ?? string.Empty, false,

                value =>

                {

                    context.SceneConfig.dialogueSpeakerName = value?.Trim() ?? string.Empty;

                    context.Persist("Dialogue speaker updated.", refreshFeatureList: false);

                });



            context.CreateText("Dialogue", 13, new Color(0.75f, 0.85f, 0.98f, 1f));

            context.CreateInputField("Enter dialogue content", context.SceneConfig.dialogueContent ?? string.Empty, true, value =>

            {

                context.SceneConfig.dialogueContent = NormalizeTextAreaValue(value);

                context.Persist("Dialogue content updated.", refreshFeatureList: false);

            });

        }



        private static string NormalizeTextAreaValue(string value)

        {

            if (string.IsNullOrWhiteSpace(value))

            {

                return string.Empty;

            }



            // 对白内容统一换行符为 \n，避免不同输入源导致格式不一致。

            return value.Replace("\r\n", "\n").Replace("\r", "\n");

        }

    }



    /// <summary>

    /// 璧勬簮璺緞鍨嬪姛鑳藉畾涔夊熀绫汇€?    /// 鐢ㄩ€旓細鎶藉彇鈥滈€夋嫨鏂囦欢 / 娓呯┖鏂囦欢鈥濈殑閫氱敤琛屼负銆?    /// </summary>

    internal abstract class AssetPathSceneFeatureDefinition : SceneFeatureDefinition

    {

        private readonly Func<SceneConfig, string> getStoredPath;

        private readonly Action<SceneConfig, string> setStoredPath;

        private readonly ExtensionFilter[] filters;

        private readonly string dialogTitle;

        private readonly string fieldLabel;

        private readonly string assetDisplayName;

        private readonly ResourceType resourceType;



        protected AssetPathSceneFeatureDefinition(

            Func<SceneConfig, string> getStoredPath,

            Action<SceneConfig, string> setStoredPath,

            ExtensionFilter[] filters,

            string dialogTitle,

            string fieldLabel,

            string assetDisplayName)

            : this(getStoredPath, setStoredPath, filters, ResourceType.Other, dialogTitle, fieldLabel, assetDisplayName)

        {

        }



        protected AssetPathSceneFeatureDefinition(

            Func<SceneConfig, string> getStoredPath,

            Action<SceneConfig, string> setStoredPath,

            ExtensionFilter[] filters,

            ResourceType resourceType,

            string dialogTitle,

            string fieldLabel,

            string assetDisplayName)

        {

            this.getStoredPath = getStoredPath;

            this.setStoredPath = setStoredPath;

            this.filters = filters;

            this.resourceType = resourceType;

            this.dialogTitle = dialogTitle;

            this.fieldLabel = fieldLabel;

            this.assetDisplayName = assetDisplayName;

        }



        public override void Build(SceneFeatureInlineEditorContext context)

        {

            string currentPath = getStoredPath?.Invoke(context.SceneConfig) ?? string.Empty;

            context.CreateText($"{fieldLabel}: {context.GetDisplayValue(currentPath)}", 13,

                new Color(0.75f, 0.85f, 0.98f, 1f));



            RectTransform row = context.CreateButtonRow();

            context.CreateButton(row, "Select File", new Color(0.22f, 0.55f, 0.85f, 1f), () =>

            {

                context.SelectAssetFile(filters, currentPath, storedPath =>

                {

                    setStoredPath?.Invoke(context.SceneConfig, storedPath);

                    context.Persist($"{assetDisplayName} updated.", refreshFeatureList: true);

                }, dialogTitle);

            });



            context.CreateButton(row, "Clear", new Color(0.45f, 0.25f, 0.25f, 1f), () =>

            {

                setStoredPath?.Invoke(context.SceneConfig, string.Empty);

                context.Persist($"{assetDisplayName} cleared.", refreshFeatureList: true);

            });

        }

    }



    /// <summary>

    /// 鍒囨崲鑳屾櫙鍔熻兘瀹氫箟銆?    /// </summary>

    internal sealed class BackgroundSceneFeatureDefinition : AssetPathSceneFeatureDefinition

    {

        public BackgroundSceneFeatureDefinition(ExtensionFilter[] imageFilters)

            : base(sceneConfig => sceneConfig.backgroundAssetPath,

                (sceneConfig, value) => sceneConfig.backgroundAssetPath = value, imageFilters, "閫夋嫨鑳屾櫙鏂囦欢", "鑳屾櫙鏂囦欢", "鑳屾櫙")

        {

        }



        public override void Build(SceneFeatureInlineEditorContext context)

        {

            string currentPath = context.SceneConfig.backgroundAssetPath ?? string.Empty;

            context.CreateText($"Background: {context.GetDisplayValue(currentPath)}", 13,

                new Color(0.75f, 0.85f, 0.98f, 1f));



            RectTransform row = context.CreateButtonRow();

            // ????????????????????????????????????

            context.CreateButton(row, "Select File", new Color(0.22f, 0.55f, 0.85f, 1f), () =>

            {

                context.SelectAssetFile(new[]

                {

                    new ExtensionFilter("Image Files", "png", "jpg", "jpeg", "bmp"),

                    new ExtensionFilter("All Files", "*")

                }, currentPath, storedPath =>

                {

                    context.SceneConfig.backgroundAssetPath = storedPath ?? string.Empty;

                    context.Persist("Background updated.", refreshFeatureList: true);

                }, "Select Background File");

            });

            context.CreateButton(row, "Library", new Color(0.2f, 0.47f, 0.66f, 1f), () =>

            {

                context.SelectResourceFromLibrary(ResourceType.Image, currentPath, storedPath =>

                {

                    context.SceneConfig.backgroundAssetPath = storedPath ?? string.Empty;

                    context.Persist("Background library selection updated.", refreshFeatureList: true);

                }, "Select Background From Library");

            });

            context.CreateButton(row, "Clear", new Color(0.45f, 0.25f, 0.25f, 1f), () =>

            {

                context.SceneConfig.backgroundAssetPath = string.Empty;

                context.Persist("Background cleared.", refreshFeatureList: true);

            });

        }



        public override string FeatureId => "Background";



        public override string DisplayName => "鍒囨崲鑳屾櫙";



        public override string Description => "Switch the background image by scene config.";



        public override int DefaultExecutionOrder => 10;



        public override string FeatureOptionButtonPrefabPath =>

            "SceneSystem/FeaturePrefabs/Options/BackgroundFeatureOptionButton";



        public override string FeatureItemPrefabPath => "SceneSystem/FeaturePrefabs/Items/BackgroundSceneFeatureItem";

    }



    /// <summary>

    /// 鍒囨崲绔嬬粯鍔熻兘瀹氫箟銆?    /// </summary>

    internal sealed class PortraitSceneFeatureDefinition : AssetPathSceneFeatureDefinition

    {

        public PortraitSceneFeatureDefinition(ExtensionFilter[] imageFilters)

            : base(sceneConfig => sceneConfig.portraitAssetPath,

                (sceneConfig, value) => sceneConfig.portraitAssetPath = value, imageFilters, "閫夋嫨绔嬬粯鏂囦欢", "绔嬬粯鏂囦欢", "绔嬬粯")

        {

        }

        public override void Build(SceneFeatureInlineEditorContext context)

        {

            string currentPath = context.SceneConfig.portraitAssetPath ?? string.Empty;

            context.CreateText($"Portrait: {context.GetDisplayValue(currentPath)}", 13,

                new Color(0.75f, 0.85f, 0.98f, 1f));



            RectTransform row = context.CreateButtonRow();

            // ????????????????? storedPath ??????????????

            context.CreateButton(row, "Select File", new Color(0.22f, 0.55f, 0.85f, 1f), () =>

            {

                context.SelectAssetFile(new[]

                {

                    new ExtensionFilter("Image Files", "png", "jpg", "jpeg", "bmp"),

                    new ExtensionFilter("All Files", "*")

                }, currentPath, storedPath =>

                {

                    context.SceneConfig.portraitAssetPath = storedPath ?? string.Empty;

                    context.Persist("Portrait updated.", refreshFeatureList: true);

                }, "Select Portrait File");

            });

            context.CreateButton(row, "Library", new Color(0.2f, 0.47f, 0.66f, 1f), () =>

            {

                context.SelectResourceFromLibrary(ResourceType.Image, currentPath, storedPath =>

                {

                    context.SceneConfig.portraitAssetPath = storedPath ?? string.Empty;

                    context.Persist("Portrait library selection updated.", refreshFeatureList: true);

                }, "Select Portrait From Library");

            });

            context.CreateButton(row, "Clear", new Color(0.45f, 0.25f, 0.25f, 1f), () =>

            {

                context.SceneConfig.portraitAssetPath = string.Empty;

                context.Persist("Portrait cleared.", refreshFeatureList: true);

            });

        }



        public override string FeatureId => "Portrait";



        public override string DisplayName => "鍒囨崲绔嬬粯";



        public override string Description => "Switch the portrait image by scene config.";



        public override int DefaultExecutionOrder => 20;



        public override string FeatureOptionButtonPrefabPath =>

            "SceneSystem/FeaturePrefabs/Options/PortraitFeatureOptionButton";



        public override string FeatureItemPrefabPath => "SceneSystem/FeaturePrefabs/Items/PortraitSceneFeatureItem";

    }



    /// <summary>

    /// 鎾斁 BGM 鍔熻兘瀹氫箟銆?    /// </summary>

    internal sealed class BgmSceneFeatureDefinition : AssetPathSceneFeatureDefinition

    {

        public BgmSceneFeatureDefinition(ExtensionFilter[] audioFilters)

            : base(sceneConfig => sceneConfig.bgmAssetPath, (sceneConfig, value) => sceneConfig.bgmAssetPath = value,

                audioFilters, "Select BGM File", "BGM File", "BGM")

        {

        }



        public override void Build(SceneFeatureInlineEditorContext context)

        {

            string currentPath = context.SceneConfig.bgmAssetPath ?? string.Empty;

            context.CreateText($"BGM: {context.GetDisplayValue(currentPath)}", 13,

                new Color(0.75f, 0.85f, 0.98f, 1f));



            RectTransform row = context.CreateButtonRow();

            // ???BGM ???????????????????????????????

            context.CreateButton(row, "Select File", new Color(0.22f, 0.55f, 0.85f, 1f), () =>

            {

                context.SelectAssetFile(new[]

                {

                    new ExtensionFilter("Audio Files", "ogg", "wav", "mp3", "flac", "aac", "m4a"),

                    new ExtensionFilter("All Files", "*")

                }, currentPath, storedPath =>

                {

                    context.SceneConfig.bgmAssetPath = storedPath ?? string.Empty;

                    context.Persist("BGM updated.", refreshFeatureList: true);

                }, "Select BGM File");

            });

            context.CreateButton(row, "Library", new Color(0.2f, 0.47f, 0.66f, 1f), () =>

            {

                context.SelectResourceFromLibrary(ResourceType.Audio, currentPath, storedPath =>

                {

                    context.SceneConfig.bgmAssetPath = storedPath ?? string.Empty;

                    context.Persist("BGM library selection updated.", refreshFeatureList: true);

                }, "Select BGM From Library");

            });

            context.CreateButton(row, "Clear", new Color(0.45f, 0.25f, 0.25f, 1f), () =>

            {

                context.SceneConfig.bgmAssetPath = string.Empty;

                context.Persist("BGM cleared.", refreshFeatureList: true);

            });

        }



        public override string FeatureId => "Bgm";



        public override string DisplayName => "鎾斁BGM";



        public override string Description => "Play background music by scene config.";



        public override int DefaultExecutionOrder => 40;



        public override string FeatureOptionButtonPrefabPath =>

            "SceneSystem/FeaturePrefabs/Options/BgmFeatureOptionButton";



        public override string FeatureItemPrefabPath => "SceneSystem/FeaturePrefabs/Items/BgmSceneFeatureItem";

    }



    /// <summary>

    /// 鍒嗘敮閫夋嫨鍔熻兘瀹氫箟銆?    /// 鐢ㄩ€旓細缁存姢閫夐」鍒楄〃銆佺洰鏍囧満鏅拰鏄剧ず浣嶇疆绛夊弬鏁般€?    /// </summary>

    internal sealed class BranchChoiceSceneFeatureDefinition : SceneFeatureDefinition

    {

        public override string FeatureId => "BranchChoice";



        public override string DisplayName => "鍒嗘敮閫夋嫨";



        public override string Description => "Show multiple options in the scene and jump after selection.";



        public override FeatureExecutionPhase DefaultExecutionPhase => FeatureExecutionPhase.Interaction;



        public override int DefaultExecutionOrder => 10;



        public override string FeatureOptionButtonPrefabPath =>

            "SceneSystem/FeaturePrefabs/Options/BranchChoiceFeatureOptionButton";



        public override string FeatureItemPrefabPath => "SceneSystem/FeaturePrefabs/Items/BranchChoiceSceneFeatureItem";



        public override SceneFeatureConfig CreateDefaultConfig()

        {

            SceneFeatureConfig featureConfig = base.CreateDefaultConfig();

            featureConfig.SetParameters(new BranchChoiceParameters

            {

                displayAnchor = CornerAnchor.Center,

                showBeforeDialogue = false,

                options = new[]

                {

                    new BranchOption

                    {

                        optionText = "閫夐」1",

                        targetSceneId = string.Empty,

                        conditionExpression = string.Empty

                    }

                }

            });

            return featureConfig;

        }



        public override void Build(SceneFeatureInlineEditorContext context)

        {

            BranchChoiceParameters parameters = context.FeatureConfig.GetParameters<BranchChoiceParameters>();

            parameters.options ??= Array.Empty<BranchOption>();



            context.CreateText($"Display Anchor: {SceneFeatureDefinitionUtility.GetAnchorLabel(parameters.displayAnchor)}", 13,

                new Color(0.75f, 0.85f, 0.98f, 1f));



            RectTransform settingRow = context.CreateButtonRow();

            context.CreateButton(settingRow, "Toggle Anchor", new Color(0.22f, 0.55f, 0.85f, 1f), () =>
            {
                parameters.displayAnchor = SceneFeatureDefinitionUtility.GetNextAnchor(parameters.displayAnchor);
                SaveParameters(context, parameters, "Branch choice anchor updated.", refreshFeatureList: false);
            });
            context.CreateButton(settingRow, parameters.showBeforeDialogue ? "Show Before Dialogue" : "Show After Dialogue",
                new Color(0.23f, 0.47f, 0.32f, 1f), () =>
                {
                    parameters.showBeforeDialogue = !parameters.showBeforeDialogue;
                    SaveParameters(context, parameters, "Branch choice timing updated.", refreshFeatureList: false);
                });

            context.CreateText("Options", 13, new Color(0.75f, 0.85f, 0.98f, 1f));
            if (parameters.options.Length == 0)
            {
                context.CreateText("No options yet. Click the button below to add one.", 12, new Color(0.88f, 0.78f, 0.45f, 1f));
            }

            for (int i = 0; i < parameters.options.Length; i++)
            {
                int optionIndex = i;
                BranchOption option = parameters.options[i] ?? new BranchOption();
                context.CreateText($"Option {optionIndex + 1}", 12, new Color(0.9f, 0.93f, 1f, 1f));
                context.CreateInputField("Option Text", option.optionText ?? string.Empty, false, value =>
                {
                    BranchChoiceParameters changed = context.FeatureConfig.GetParameters<BranchChoiceParameters>();
                    EnsureBranchOptionArray(changed, optionIndex);
                    changed.options[optionIndex].optionText = value?.Trim() ?? string.Empty;
                    SaveParameters(context, changed, "Branch option text updated.", refreshFeatureList: false);
                });
                context.CreateInputField("Target Scene ID", option.targetSceneId ?? string.Empty, false, value =>
                {
                    BranchChoiceParameters changed = context.FeatureConfig.GetParameters<BranchChoiceParameters>();
                    EnsureBranchOptionArray(changed, optionIndex);
                    changed.options[optionIndex].targetSceneId = value?.Trim() ?? string.Empty;
                    SaveParameters(context, changed, "Branch option target updated.", refreshFeatureList: false);
                });
                context.CreateInputField("Condition Expression (optional)", option.conditionExpression ?? string.Empty, false, value =>
                {
                    BranchChoiceParameters changed = context.FeatureConfig.GetParameters<BranchChoiceParameters>();
                    EnsureBranchOptionArray(changed, optionIndex);
                    changed.options[optionIndex].conditionExpression = value?.Trim() ?? string.Empty;
                    SaveParameters(context, changed, "Branch option condition updated.", refreshFeatureList: false);
                });

                RectTransform optionRow = context.CreateButtonRow();
                context.CreateButton(optionRow, "Remove Option", new Color(0.55f, 0.24f, 0.24f, 1f), () =>
                {
                    BranchChoiceParameters changed = context.FeatureConfig.GetParameters<BranchChoiceParameters>();
                    changed.options = RemoveBranchOption(changed.options, optionIndex);
                    SaveParameters(context, changed, "Branch option removed.", refreshFeatureList: true);
                });
            }

            RectTransform addRow = context.CreateButtonRow();
            context.CreateButton(addRow, "Add Option", new Color(0.25f, 0.53f, 0.33f, 1f), () =>
            {
                BranchChoiceParameters changed = context.FeatureConfig.GetParameters<BranchChoiceParameters>();
                changed.options = AppendBranchOption(changed.options);
                SaveParameters(context, changed, "Branch option added.", refreshFeatureList: true);
            });


        }



        private static void SaveParameters(SceneFeatureInlineEditorContext context, BranchChoiceParameters parameters,

            string successMessage, bool refreshFeatureList)

        {

            context.FeatureConfig.SetParameters(parameters);

            context.Persist(successMessage, refreshFeatureList);

        }



        private static void EnsureBranchOptionArray(BranchChoiceParameters parameters, int optionIndex)

        {

            parameters.options ??= Array.Empty<BranchOption>();

            if (optionIndex < parameters.options.Length && parameters.options[optionIndex] != null)

            {

                return;

            }



            BranchOption[] resizedOptions = new BranchOption[Mathf.Max(parameters.options.Length, optionIndex + 1)];

            for (int i = 0; i < parameters.options.Length; i++)

            {

                resizedOptions[i] = parameters.options[i];

            }



            for (int i = 0; i < resizedOptions.Length; i++)

            {

                resizedOptions[i] ??= new BranchOption();

            }



            parameters.options = resizedOptions;

        }



        private static BranchOption[] AppendBranchOption(BranchOption[] sourceOptions)

        {

            sourceOptions ??= Array.Empty<BranchOption>();

            BranchOption[] options = new BranchOption[sourceOptions.Length + 1];

            for (int i = 0; i < sourceOptions.Length; i++)

            {

                options[i] = sourceOptions[i] != null ? sourceOptions[i].Clone() : new BranchOption();

            }



            options[sourceOptions.Length] = new BranchOption

            {

                optionText = $"閫夐」{sourceOptions.Length + 1}",

                targetSceneId = string.Empty,

                conditionExpression = string.Empty

            };

            return options;

        }



        private static BranchOption[] RemoveBranchOption(BranchOption[] sourceOptions, int removeIndex)

        {

            if (sourceOptions == null || sourceOptions.Length == 0 || removeIndex < 0 ||

                removeIndex >= sourceOptions.Length)

            {

                return Array.Empty<BranchOption>();

            }



            List<BranchOption> options = new List<BranchOption>(sourceOptions.Length - 1);

            for (int i = 0; i < sourceOptions.Length; i++)

            {

                if (i == removeIndex)

                {

                    continue;

                }



                options.Add(sourceOptions[i] != null ? sourceOptions[i].Clone() : new BranchOption());

            }



            return options.ToArray();

        }

    }



    /// <summary>

    /// 瑙掕惤澶村儚鍔熻兘瀹氫箟銆?    /// 鐢ㄩ€旓細绠＄悊澶村儚璧勬簮銆侀敋鐐广€佸亸绉诲拰鎸佺画鏃堕棿绛夊弬鏁般€?    /// </summary>

    internal sealed class CornerPortraitSceneFeatureDefinition : SceneFeatureDefinition

    {

        private static readonly ExtensionFilter[] PortraitFilters =

        {

            new ExtensionFilter("鍥剧墖鏂囦欢", "png", "jpg", "jpeg", "bmp"),

            new ExtensionFilter("鍏ㄩ儴鏂囦欢", "*")

        };



        public override string FeatureId => "CornerPortrait";



        public override string DisplayName => "瑙掕惤澶村儚";



        public override string Description => "Show a corner portrait with anchor and offset settings.";



        public override int DefaultExecutionOrder => 25;



        public override string FeatureOptionButtonPrefabPath =>

            "SceneSystem/FeaturePrefabs/Options/CornerPortraitFeatureOptionButton";



        public override string FeatureItemPrefabPath =>

            "SceneSystem/FeaturePrefabs/Items/CornerPortraitSceneFeatureItem";



        public override SceneFeatureConfig CreateDefaultConfig()

        {

            SceneFeatureConfig featureConfig = base.CreateDefaultConfig();

            featureConfig.SetParameters(new CornerPortraitParameters());

            return featureConfig;

        }



        public override void Build(SceneFeatureInlineEditorContext context)

        {

            CornerPortraitParameters parameters = context.FeatureConfig.GetParameters<CornerPortraitParameters>();



            context.CreateText($"Portrait: {context.GetDisplayValue(parameters.portraitAssetPath)}", 13,

                new Color(0.75f, 0.85f, 0.98f, 1f));



            RectTransform assetRow = context.CreateButtonRow();

            context.CreateButton(assetRow, "閫夋嫨澶村儚", new Color(0.22f, 0.55f, 0.85f, 1f), () =>

            {

                context.SelectAssetFile(PortraitFilters, parameters.portraitAssetPath, storedPath =>

                {

                    CornerPortraitParameters changed = context.FeatureConfig.GetParameters<CornerPortraitParameters>();

                    changed.portraitAssetPath = storedPath ?? string.Empty;

                    SaveParameters(context, changed, "Corner portrait updated.", refreshFeatureList: true);

                }, "閫夋嫨瑙掕惤澶村儚鏂囦欢");

            });

            context.CreateButton(assetRow, "娓呯┖澶村儚", new Color(0.45f, 0.25f, 0.25f, 1f), () =>

            {

                CornerPortraitParameters changed = context.FeatureConfig.GetParameters<CornerPortraitParameters>();

                changed.portraitAssetPath = string.Empty;

                SaveParameters(context, changed, "Corner portrait cleared.", refreshFeatureList: true);

            });



            context.CreateText($"Anchor: {SceneFeatureDefinitionUtility.GetAnchorLabel(parameters.anchor)}", 13,

                new Color(0.75f, 0.85f, 0.98f, 1f));

            RectTransform anchorRow = context.CreateButtonRow();

            context.CreateButton(anchorRow, "鍒囨崲閿氱偣", new Color(0.22f, 0.55f, 0.85f, 1f), () =>

            {

                CornerPortraitParameters changed = context.FeatureConfig.GetParameters<CornerPortraitParameters>();

                changed.anchor = SceneFeatureDefinitionUtility.GetNextAnchor(changed.anchor);

                SaveParameters(context, changed, "宸叉洿鏂拌钀藉ご鍍忛敋鐐广€?, refreshFeatureList: false);

            });

            context.CreateButton(anchorRow, parameters.autoShowOnEnter ? "杩涘叆鍦烘櫙鑷姩鏄剧ず" : "鎵嬪姩鎺у埗鏄剧ず",

                new Color(0.23f, 0.47f, 0.32f, 1f), () =>

                {

                    CornerPortraitParameters changed = context.FeatureConfig.GetParameters<CornerPortraitParameters>();

                    changed.autoShowOnEnter = !changed.autoShowOnEnter;

                    SaveParameters(context, changed, "宸叉洿鏂拌钀藉ご鍍忔樉绀烘柟寮忋€?, refreshFeatureList: false);

                });



            context.CreateText("X 鍋忕Щ锛?, 13, new Color(0.75f, 0.85f, 0.98f, 1f));

            context.CreateInputField("榛樿 20", parameters.offsetX.ToString("0.##"), false, value =>

            {

                if (!SceneFeatureDefinitionUtility.TryParseFloat(value, parameters.offsetX, out float parsedValue))

                {

                    return;

                }



                CornerPortraitParameters changed = context.FeatureConfig.GetParameters<CornerPortraitParameters>();

                changed.offsetX = parsedValue;

                SaveParameters(context, changed, "宸叉洿鏂板ご鍍?X 鍋忕Щ銆?, refreshFeatureList: false);

            });

            context.CreateText("Y 鍋忕Щ锛?, 13, new Color(0.75f, 0.85f, 0.98f, 1f));

            context.CreateInputField("榛樿 20", parameters.offsetY.ToString("0.##"), false, value =>

            {

                if (!SceneFeatureDefinitionUtility.TryParseFloat(value, parameters.offsetY, out float parsedValue))

                {

                    return;

                }



                CornerPortraitParameters changed = context.FeatureConfig.GetParameters<CornerPortraitParameters>();

                changed.offsetY = parsedValue;

                SaveParameters(context, changed, "宸叉洿鏂板ご鍍?Y 鍋忕Щ銆?, refreshFeatureList: false);

            });

            context.CreateText("缂╂斁姣斾緥锛?, 13, new Color(0.75f, 0.85f, 0.98f, 1f));

            context.CreateInputField("榛樿 1", parameters.scale.ToString("0.##"), false, value =>

            {

                if (!SceneFeatureDefinitionUtility.TryParseFloat(value, parameters.scale, out float parsedValue))

                {

                    return;

                }



                CornerPortraitParameters changed = context.FeatureConfig.GetParameters<CornerPortraitParameters>();

                changed.scale = Mathf.Max(0.1f, parsedValue);

                SaveParameters(context, changed, "宸叉洿鏂板ご鍍忕缉鏀俱€?, refreshFeatureList: false);

            });

            context.CreateText("鎸佺画鏃堕棿锛?, 13, new Color(0.75f, 0.85f, 0.98f, 1f));

            context.CreateInputField("0 琛ㄧず鎸佺画鏁翠釜鍦烘櫙", parameters.durationSeconds.ToString("0.##"), false, value =>

            {

                if (!SceneFeatureDefinitionUtility.TryParseFloat(value, parameters.durationSeconds,

                        out float parsedValue))

                {

                    return;

                }



                CornerPortraitParameters changed = context.FeatureConfig.GetParameters<CornerPortraitParameters>();

                changed.durationSeconds = Mathf.Max(0f, parsedValue);

                SaveParameters(context, changed, "宸叉洿鏂板ご鍍忔寔缁椂闂淬€?, refreshFeatureList: false);

            });

        }



        private static void SaveParameters(SceneFeatureInlineEditorContext context, CornerPortraitParameters parameters,

            string successMessage, bool refreshFeatureList)

        {

            context.FeatureConfig.SetParameters(parameters);

            context.Persist(successMessage, refreshFeatureList);

        }

    }



    /// <summary>

    /// 鍦烘櫙鍔熻兘瀹氫箟娉ㄥ唽琛ㄣ€?    /// 鐢ㄩ€旓細闆嗕腑缁存姢鈥滃姛鑳?ID -> 鍔熻兘瀹氫箟鈥濈殑鏄犲皠銆?    /// 褰卞搷锛氫袱涓潰鏉块兘鍙€氳繃杩欓噷鍙栧畾涔夛紝閬垮厤瀹炵幇鍒嗘暎銆?    /// </summary>

    /// <summary>

    /// 鍒囨崲鍦烘櫙鍔熻兘瀹氫箟銆?    /// 鐢ㄩ€旓細閰嶇疆鐩爣鍦烘櫙 ID锛屽苟鏄庣‘璇ュ姛鑳芥墽琛屽悗浼氫腑鏂綋鍓嶅満鏅墿浣欐楠ゃ€?    /// </summary>

    internal sealed class SceneJumpSceneFeatureDefinition : SceneFeatureDefinition

    {

        public override string FeatureId => "SceneJump";



        public override string DisplayName => "鍒囨崲鍦烘櫙";



        public override string Description => "Jump to the target scene and stop executing the current scene.";



        public override FeatureExecutionPhase DefaultExecutionPhase => FeatureExecutionPhase.Transition;



        public override int DefaultExecutionOrder => 10;



        // 复用现有 prefab 样式，避免为转场功能临时拼装基础界面。

        public override string FeatureOptionButtonPrefabPath =>

            "SceneSystem/FeaturePrefabs/Options/BranchChoiceFeatureOptionButton";



        public override string FeatureItemPrefabPath =>

            "SceneSystem/FeaturePrefabs/Items/BranchChoiceSceneFeatureItem";



        public override SceneFeatureConfig CreateDefaultConfig()

        {

            SceneFeatureConfig featureConfig = base.CreateDefaultConfig();

            featureConfig.SetParameters(new SceneJumpParameters());

            return featureConfig;

        }



        public override void Build(SceneFeatureInlineEditorContext context)

        {

            SceneJumpParameters parameters = context.FeatureConfig.GetParameters<SceneJumpParameters>();



            context.CreateText("鐩爣鍦烘櫙 ID", 13, new Color(0.75f, 0.85f, 0.98f, 1f));

            context.CreateInputField("杈撳叆瑕佸垏鎹㈠埌鐨勫満鏅?ID", parameters.targetSceneId ?? string.Empty, false, value =>

            {

                SceneJumpParameters changed = context.FeatureConfig.GetParameters<SceneJumpParameters>();

                changed.targetSceneId = value?.Trim() ?? string.Empty;

                SaveParameters(context, changed, "宸叉洿鏂板垏鎹㈠満鏅洰鏍囥€?, refreshFeatureList: false);

            });



            context.CreateText("鎵ц鍚庝細绔嬪嵆鍋滄褰撳墠鍦烘櫙鍓╀綑鍔熻兘銆?, 12, new Color(0.88f, 0.78f, 0.45f, 1f));

        }



        private static void SaveParameters(SceneFeatureInlineEditorContext context, SceneJumpParameters parameters,

            string successMessage, bool refreshFeatureList)

        {

            context.FeatureConfig.SetParameters(parameters);

            context.Persist(successMessage, refreshFeatureList);

        }

    }



    /// <summary>

    /// 缁撴潫娓告垙鍔熻兘瀹氫箟銆?    /// 鐢ㄩ€旓細缁撴潫褰撳墠娓告垙娴佺▼锛屽苟閫氳繃鐜版湁涓荤晫闈㈣繑鍥炴祻瑙堟€併€?    /// </summary>

    internal sealed class EndGameSceneFeatureDefinition : SceneFeatureDefinition

    {

        public override string FeatureId => "EndGame";



        public override string DisplayName => "缁撴潫娓告垙";



        public override string Description => "End the current game flow and return to the main workspace.";



        public override FeatureExecutionPhase DefaultExecutionPhase => FeatureExecutionPhase.Transition;



        public override int DefaultExecutionOrder => 100;



        public override string FeatureOptionButtonPrefabPath =>

            "SceneSystem/FeaturePrefabs/Options/DialogueFeatureOptionButton";



        public override string FeatureItemPrefabPath =>

            "SceneSystem/FeaturePrefabs/Items/DialogueSceneFeatureItem";



        public override void Build(SceneFeatureInlineEditorContext context)

        {

            context.CreateText("璇ュ姛鑳芥棤闇€棰濆鍙傛暟銆?, 13, new Color(0.75f, 0.85f, 0.98f, 1f));

            context.CreateText("鎵ц鍚庝細娓呯悊褰撳墠椤圭洰鐘舵€侊紝骞惰繑鍥炰富鐣岄潰銆?, 12, new Color(0.88f, 0.78f, 0.45f, 1f));

        }

    }



    /// <summary>

    /// 璋冪敤鍦烘櫙鍔熻兘瀹氫箟銆?    /// 鐢ㄩ€旓細閰嶇疆闇€瑕佷綔涓哄瓙娴佺▼鎵ц鐨勭洰鏍囧満鏅紝鎵ц瀹屾垚鍚庣户缁埗鍦烘櫙涓嬩竴鏉″姛鑳姐€?    /// </summary>

    internal sealed class CallSceneSceneFeatureDefinition : SceneFeatureDefinition

    {

        public override string FeatureId => "CallScene";



        public override string DisplayName => "璋冪敤鍦烘櫙";



        public override string Description => "Execute the target scene as a sub-flow, then continue the current scene.";



        public override FeatureExecutionPhase DefaultExecutionPhase => FeatureExecutionPhase.Interaction;



        public override int DefaultExecutionOrder => 300;



        // 复用现有功能按钮样式，避免为调用场景临时创建基础 UI。

        public override string FeatureOptionButtonPrefabPath =>

            "SceneSystem/FeaturePrefabs/Options/BranchChoiceFeatureOptionButton";



        public override string FeatureItemPrefabPath =>

            "SceneSystem/FeaturePrefabs/Items/BranchChoiceSceneFeatureItem";



        public override SceneFeatureConfig CreateDefaultConfig()

        {

            SceneFeatureConfig featureConfig = base.CreateDefaultConfig();

            featureConfig.SetParameters(new CallSceneParameters());

            return featureConfig;

        }



        public override void Build(SceneFeatureInlineEditorContext context)

        {

            CallSceneParameters parameters = context.FeatureConfig.GetParameters<CallSceneParameters>();



            context.CreateText("鐩爣鍦烘櫙 ID", 13, new Color(0.75f, 0.85f, 0.98f, 1f));

            context.CreateInputField("杈撳叆瑕佽皟鐢ㄧ殑鍦烘櫙 ID", parameters.targetSceneId ?? string.Empty, false, value =>

            {

                CallSceneParameters changed = context.FeatureConfig.GetParameters<CallSceneParameters>();

                changed.targetSceneId = value?.Trim() ?? string.Empty;

                SaveParameters(context, changed, "宸叉洿鏂拌皟鐢ㄥ満鏅洰鏍囥€?, refreshFeatureList: false);

            });



            context.CreateText("璋冪敤鍦烘櫙鎵ц瀹屾垚鍚庯紝浼氱户缁墽琛屽綋鍓嶅満鏅笅涓€鏉″姛鑳姐€?, 12,

                new Color(0.88f, 0.78f, 0.45f, 1f));

        }



        private static void SaveParameters(SceneFeatureInlineEditorContext context, CallSceneParameters parameters,

            string successMessage, bool refreshFeatureList)

        {

            context.FeatureConfig.SetParameters(parameters);

            context.Persist(successMessage, refreshFeatureList);

        }

    }



    internal static class SceneFeatureDefinitionRegistry

    {

        private static readonly ExtensionFilter[] ImageFilters =

        {

            new ExtensionFilter("鍥剧墖鏂囦欢", "png", "jpg", "jpeg", "bmp"),

            new ExtensionFilter("鍏ㄩ儴鏂囦欢", "*")

        };



        private static readonly ExtensionFilter[] AudioFilters =

        {

            new ExtensionFilter("闊抽鏂囦欢", "ogg", "wav", "mp3", "flac", "aac", "m4a"),

            new ExtensionFilter("鍏ㄩ儴鏂囦欢", "*")

        };



        private static readonly SceneFeatureDefinition[] Definitions =

        {

            new DialogueSceneFeatureDefinition(),

            new BackgroundSceneFeatureDefinition(ImageFilters),

            new PortraitSceneFeatureDefinition(ImageFilters),

            new BgmSceneFeatureDefinition(AudioFilters),

            new BranchChoiceSceneFeatureDefinition(),

            new CornerPortraitSceneFeatureDefinition(),

            new SceneJumpSceneFeatureDefinition(),

            new CallSceneSceneFeatureDefinition(),

            new EndGameSceneFeatureDefinition()

        };



        private static readonly Dictionary<string, SceneFeatureDefinition> DefinitionLookup = CreateDefinitionLookup();

        private static readonly SceneFeatureOption[] FeatureOptions = CreateFeatureOptions();



        public static IReadOnlyList<SceneFeatureDefinition> GetDefinitions()

        {

            return Definitions;

        }



        public static IReadOnlyList<SceneFeatureOption> GetFeatureOptions()

        {

            return FeatureOptions;

        }



        public static bool TryGetDefinition(string featureId, out SceneFeatureDefinition definition)

        {

            definition = null;

            if (string.IsNullOrWhiteSpace(featureId))

            {

                return false;

            }



            return DefinitionLookup.TryGetValue(featureId.Trim(), out definition);

        }



        private static Dictionary<string, SceneFeatureDefinition> CreateDefinitionLookup()

        {

            Dictionary<string, SceneFeatureDefinition> lookup =

                new Dictionary<string, SceneFeatureDefinition>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < Definitions.Length; i++)

            {

                SceneFeatureDefinition definition = Definitions[i];

                if (definition == null || string.IsNullOrWhiteSpace(definition.FeatureId))

                {

                    continue;

                }



                lookup[definition.FeatureId] = definition;

            }



            return lookup;

        }



        private static SceneFeatureOption[] CreateFeatureOptions()

        {

            List<SceneFeatureOption> options = new List<SceneFeatureOption>(Definitions.Length);

            for (int i = 0; i < Definitions.Length; i++)

            {

                SceneFeatureDefinition definition = Definitions[i];

                if (definition == null)

                {

                    continue;

                }



                options.Add(new SceneFeatureOption

                {

                    featureId = definition.FeatureId,

                    displayName = definition.DisplayName,

                    description = definition.Description

                });

            }



            return options.ToArray();

        }

    }



    /// <summary>

    /// 鍦烘櫙鍔熻兘瀹氫箟杈呭姪宸ュ叿銆?    /// 鐢ㄩ€旓細鏀舵暃澶氫釜鍔熻兘鍏变韩鐨勯敋鐐逛笌鏁板€煎鐞嗛€昏緫銆?    /// </summary>

    internal static class SceneFeatureDefinitionUtility

    {

        public static CornerAnchor GetNextAnchor(CornerAnchor currentAnchor)

        {

            CornerAnchor[] anchors = (CornerAnchor[])Enum.GetValues(typeof(CornerAnchor));

            int currentIndex = Array.IndexOf(anchors, currentAnchor);

            int nextIndex = currentIndex >= 0 ? (currentIndex + 1) % anchors.Length : 0;

            return anchors[nextIndex];

        }



        public static string GetAnchorLabel(CornerAnchor anchor)

        {

            switch (anchor)

            {

                case CornerAnchor.TopLeft:

                    return "宸︿笂";

                case CornerAnchor.TopCenter:

                    return "涓婁腑";

                case CornerAnchor.TopRight:

                    return "鍙充笂";

                case CornerAnchor.CenterLeft:

                    return "宸︿腑";

                case CornerAnchor.Center:

                    return "灞呬腑";

                case CornerAnchor.CenterRight:

                    return "鍙充腑";

                case CornerAnchor.BottomLeft:

                    return "宸︿笅";

                case CornerAnchor.BottomCenter:

                    return "涓嬩腑";

                case CornerAnchor.BottomRight:

                    return "鍙充笅";

                default:

                    return anchor.ToString();

            }

        }



        public static bool TryParseFloat(string value, float fallbackValue, out float parsedValue)

        {

            if (float.TryParse(value, out parsedValue))

            {

                return true;

            }



            parsedValue = fallbackValue;

            return false;

        }

    }

}
#endif
