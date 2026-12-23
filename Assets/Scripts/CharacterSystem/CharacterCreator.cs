using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using VisualNovelTool.Runtime.IO;
using VisualNovelTool.Runtime.Projects;

namespace VisualNovelTool.Runtime.Characters
{
    public sealed class CharacterCreationResult
    {
        public CharacterConfig CharacterConfig;
        public string CharacterFilePath;
    }

    public sealed class CharacterCreator : MonoBehaviour
    {
        // 角色 ID 输入框决定角色配置文件名和唯一标识，必须保持唯一且可作为文件名。
        private InputField characterIdInputField;

        // 角色名称输入框用于角色列表和配置面板展示，不参与文件命名。
        private InputField characterNameInputField;

        // 新建角色按钮来自场景固定 UGUI，创建器只负责绑定业务行为。
        private Button createCharacterButton;

        private bool initialized;

        public event Action<CharacterCreationResult> CharacterCreated;

        public event Action<string> CharacterCreateFailed;

        public void Initialize()
        {
            if (initialized)
            {
                return;
            }

            CacheUiReferences();
            RegisterButtonEvents();
            SetInteractable(!string.IsNullOrWhiteSpace(ProjectLoader.CurrentProjectRootPath));
            initialized = true;
        }

        public void SetInteractable(bool interactable)
        {
            if (characterIdInputField != null)
            {
                characterIdInputField.interactable = interactable;
            }

            if (characterNameInputField != null)
            {
                characterNameInputField.interactable = interactable;
            }

            if (createCharacterButton != null)
            {
                createCharacterButton.interactable = interactable;
            }
        }

        public void ClearInput()
        {
            if (characterIdInputField != null)
            {
                characterIdInputField.text = string.Empty;
            }

            if (characterNameInputField != null)
            {
                characterNameInputField.text = string.Empty;
            }
        }

        // 新建角色会在当前项目 Scenario/Characters 下创建独立 JSON，失败时会清理半成品文件避免脏数据进入列表。
        public bool TryCreateCharacter(
            string projectRootPath,
            string characterId,
            string characterName,
            out CharacterCreationResult result,
            out string errorMessage)
        {
            result = null;
            errorMessage = string.Empty;

            string normalizedProjectRootPath = PathManager.NormalizePath(projectRootPath);
            if (string.IsNullOrWhiteSpace(normalizedProjectRootPath))
            {
                errorMessage = "当前尚未打开项目，无法创建角色。";
                return false;
            }

            if (!DirectoryManager.Exists(normalizedProjectRootPath))
            {
                errorMessage = $"项目目录不存在: {normalizedProjectRootPath}";
                return false;
            }

            string trimmedCharacterId = characterId?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trimmedCharacterId))
            {
                errorMessage = "角色 ID 不能为空。";
                return false;
            }

            char[] invalidChars = Path.GetInvalidFileNameChars();
            if (trimmedCharacterId.IndexOfAny(invalidChars) >= 0)
            {
                errorMessage = $"角色 ID 包含非法字符: {trimmedCharacterId}";
                return false;
            }

            string trimmedCharacterName = characterName?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trimmedCharacterName))
            {
                errorMessage = "角色名称不能为空。";
                return false;
            }

            string characterDirectoryPath = PathManager.GetProjectCharacterConfigsDirectoryByRoot(normalizedProjectRootPath);
            string characterFilePath = PathManager.GetCharacterJsonPathByRoot(normalizedProjectRootPath, trimmedCharacterId);
            if (FileManager.Exists(characterFilePath))
            {
                errorMessage = $"已存在同 ID 角色: {trimmedCharacterId}";
                return false;
            }

            try
            {
                DirectoryManager.CreateDirectory(characterDirectoryPath);

                CharacterConfig characterConfig = CharacterConfig.CreateNew(trimmedCharacterId, trimmedCharacterName);
                FileManager.WriteJson(characterFilePath, characterConfig);

                result = new CharacterCreationResult
                {
                    CharacterConfig = characterConfig,
                    CharacterFilePath = characterFilePath
                };
                return true;
            }
            catch (Exception exception)
            {
                FileManager.DeleteFile(characterFilePath);
                errorMessage = $"创建角色失败: {exception.Message}";
                return false;
            }
        }

        private void CacheUiReferences()
        {
            characterIdInputField = RequireChild<InputField>("WorkspaceRoot/CharacterManagementRoot/CharacterDetailSection/CharacterIdInputField");
            characterNameInputField = RequireChild<InputField>("WorkspaceRoot/CharacterManagementRoot/CharacterDetailSection/CharacterNameInputField");
            createCharacterButton = RequireChild<Button>("WorkspaceRoot/CharacterManagementRoot/CharacterDetailSection/CharacterActionButtonsRoot/CreateCharacterButton");
        }

        private void RegisterButtonEvents()
        {
            createCharacterButton.onClick.RemoveAllListeners();
            createCharacterButton.onClick.AddListener(HandleCreateClicked);
        }

        private void HandleCreateClicked()
        {
            if (!TryCreateCharacter(
                    ProjectLoader.CurrentProjectRootPath,
                    characterIdInputField.text,
                    characterNameInputField.text,
                    out CharacterCreationResult result,
                    out string errorMessage))
            {
                CharacterCreateFailed?.Invoke(errorMessage);
                return;
            }

            ClearInput();
            CharacterCreated?.Invoke(result);
        }

        private T RequireChild<T>(string path) where T : Component
        {
            Transform target = transform.Find(path);
            if (target == null)
            {
                throw new InvalidOperationException($"找不到角色创建节点: {path}");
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
