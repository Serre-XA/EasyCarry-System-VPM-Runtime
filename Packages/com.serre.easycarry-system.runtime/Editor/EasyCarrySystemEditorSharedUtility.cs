using System;
using System.Collections.Generic;
using System.Reflection;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;

namespace Serre.EasyCarrySystem.Editor
{
    internal enum EasyCarrySystemEditorOnlyState
    {
        None,
        Both,
        ItemOnly,
        GeneratedSystemOnly,
    }

    [InitializeOnLoad]
    internal static class EasyCarrySystemEditorSharedUtility
    {
        private const string RuntimeLogoRelativePath = "Editor/Images/EasyCarrySystem_Logo_Runtime.png";
        private const string AuthoringLogoRelativePath = "Editor/Images/EasyCarrySystem_Logo_Authoring.png";
        private const string FallbackLogoRelativePath = "Editor/Images/EasyCarrySystem_Logo.png";
        private const string ComponentIconRelativePath = "Editor/Images/EasyCarrySystem_Icon.png";
        private const string ItemReferenceScriptRelativePath = "Runtime/EasyCarrySystemItemReference.cs";
        // The throw handles belong to one inspector, but the lock applies to all views of the item.
        private static readonly HashSet<EasyCarrySystemItemReference> ThrowEditors =
            new HashSet<EasyCarrySystemItemReference>();

        internal static void SetThrowEditing(EasyCarrySystemItemReference item, bool active)
        {
            if (active) ThrowEditors.Add(item);
            else ThrowEditors.Remove(item);
        }

        internal static bool AdjustmentBlocked(EasyCarrySystemItemReference item, bool current = false)
        {
            return !current && (ThrowEditors.Contains(item) || item.AnyAttachPointEditing()
                || item.CIItemSizeEditing || item.CIItemSizeContactEditing
                || item.CIInputContactEditing || item.CIOutputContactEditing || item.AnyContactEditing());
        }

        private static Texture2D runtimeLogo;
        private static Texture2D authoringLogo;
        private static Texture2D easyCarrySystemComponentIcon;
        private static bool componentIconApplied;
        private static double nextComponentIconLoadTime;
        private static bool hasAttachPointTransformClipboard;
        private static Vector3 attachPointClipboardPosition;
        private static Vector3 attachPointClipboardRotation;

        internal const string SourceTransformPath = "Sources.source0.SourceTransform";
        internal const string SourcePositionOffsetPath = "Sources.source0.ParentPositionOffset";
        internal const string SourceRotationOffsetPath = "Sources.source0.ParentRotationOffset";
        internal const string ContactShapeTypePath = "shapeType";
        internal const string ContactRadiusPath = "radius";
        internal const string ContactHeightPath = "height";
        internal const string ContactSizePath = "size";
        private static readonly Dictionary<EditorWindow, bool> inspectorLockStates = new Dictionary<EditorWindow, bool>();
        private static readonly Type InspectorWindowType =
            typeof(EditorWindow).Assembly.GetType("UnityEditor.InspectorWindow");
        private static readonly PropertyInfo InspectorIsLockedProperty =
            InspectorWindowType?.GetProperty("isLocked", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly Type SceneHierarchyWindowType =
            typeof(EditorWindow).Assembly.GetType("UnityEditor.SceneHierarchyWindow");
        private static readonly MethodInfo SetExpandedRecursiveMethod =
            SceneHierarchyWindowType?.GetMethod(
                "SetExpandedRecursive",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                new[] { typeof(int), typeof(bool) },
                null);


        internal static readonly string[] AttachPointNames =
        {
            "AP_Hand_L", "AP_Hand_R", "AP_00", "AP_01", "AP_02", "AP_03", "AP_04", "AP_05", "AP_06",
        };

        internal static readonly string[] NumberedAttachPointNames =
        {
            "AP_00", "AP_01", "AP_02", "AP_03", "AP_04", "AP_05", "AP_06",
        };

        internal static readonly string[] ContactNames =
        {
            "AP_Contact_Hand_L", "AP_Contact_Hand_R", "AP_Contact_00", "AP_Contact_01", "AP_Contact_02",
            "AP_Contact_03", "AP_Contact_04", "AP_Contact_05", "AP_Contact_06",
        };

        internal static readonly string[] ItemInputContactNames =
        {
            "CI_Input_GrabBlocked", "CI_Input_ForceReturn",
        };

        internal static readonly string[] ItemOutputContactNames =
        {
            "CI_Output_IsGrabbed_L", "CI_Output_IsGrabbed_R", "CI_Output_IsCarried",
        };

        private static readonly string[] ItemAttachedParameterNames =
        {
            "AttachPoint/00/ItemAttached", "AttachPoint/01/ItemAttached", "AttachPoint/02/ItemAttached",
            "AttachPoint/03/ItemAttached", "AttachPoint/04/ItemAttached", "AttachPoint/05/ItemAttached",
            "AttachPoint/06/ItemAttached",
        };

        static EasyCarrySystemEditorSharedUtility()
        {
            EditorApplication.playModeStateChanged += ResetAllAttachPointsToAP00OnPlayMode;
            EditorApplication.hierarchyChanged += QueueScaleLinkRefresh;
            Undo.undoRedoPerformed += QueueScaleLinkRefresh;
            AssemblyReloadEvents.beforeAssemblyReload += UnlockInspector;
        }

        internal sealed class AttachPointContentScope : GUI.Scope
        {
            private readonly int previousIndent;

            internal AttachPointContentScope(float leftMargin = 15f)
            {
                previousIndent = EditorGUI.indentLevel;
                GUILayout.BeginHorizontal();
                GUILayout.Space(leftMargin);
                GUILayout.BeginVertical();
                EditorGUI.indentLevel = 0;
            }

            protected override void CloseScope()
            {
                EditorGUI.indentLevel = previousIndent;
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
            }
        }

        internal sealed class HorizontalMarginScope : GUI.Scope
        {
            private readonly float margin;

            internal HorizontalMarginScope(float margin = 12f)
            {
                this.margin = margin;
                GUILayout.BeginHorizontal();
                GUILayout.Space(margin);
            }

            protected override void CloseScope()
            {
                GUILayout.Space(margin);
                GUILayout.EndHorizontal();
            }
        }

        internal static void DrawRuntimeLogoHeader()
        {
            DrawLogoHeader(RuntimeLogoRelativePath, "Runtime", ref runtimeLogo);
        }

        internal static void DrawAuthoringLogoHeader()
        {
            DrawLogoHeader(AuthoringLogoRelativePath, "Authoring", ref authoringLogo);
        }

        private static void DrawLogoHeader(string logoRelativePath, string editionLabel, ref Texture2D logo)
        {
            ApplyComponentIcon();

            var logoAssetPath = EasyCarrySystemPackageAssets.GetAssetPath(logoRelativePath);
            var loadedLogoPath = logo != null ? AssetDatabase.GetAssetPath(logo) : string.Empty;
            if (logo == null || loadedLogoPath != logoAssetPath)
            {
                var editionLogo = EasyCarrySystemPackageAssets.LoadAsset<Texture2D>(logoRelativePath);
                if (editionLogo != null)
                {
                    logo = editionLogo;
                }
                else if (logo == null)
                {
                    logo = EasyCarrySystemPackageAssets.LoadAsset<Texture2D>(FallbackLogoRelativePath);
                }
            }

            if (logo == null)
            {
                DrawTextLogoHeader(editionLabel);
                return;
            }

            var availableWidth = Mathf.Max(160f, EditorGUIUtility.currentViewWidth - 36f);
            var height = Mathf.Clamp(availableWidth / 4f, 64f, 112f);
            using (new HorizontalMarginScope())
            {
                var rect = GUILayoutUtility.GetRect(0f, height, GUILayout.ExpandWidth(true));
                GUI.DrawTexture(rect, logo, ScaleMode.ScaleToFit, true);
            }

            EditorGUILayout.Space(6f);
        }

        private static void DrawTextLogoHeader(string editionLabel)
        {
            var titleStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 20
            };
            var editionStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 12
            };

            using (new HorizontalMarginScope())
            using (new EditorGUILayout.VerticalScope())
            {
                EditorGUILayout.LabelField("Easy Carry System", titleStyle, GUILayout.Height(28f));
                EditorGUILayout.LabelField(editionLabel, editionStyle, GUILayout.Height(18f));
            }

            EditorGUILayout.Space(6f);
        }

        internal static void DrawEasyCarrySystemReference(EasyCarrySystemItemReference targets)
        {
            var easyCarrySystemObject = targets != null ? targets.GeneratedEasyCarrySystem : null;
            using (new HorizontalMarginScope())
            {
                var rect = EditorGUILayout.GetControlRect();
                var label = new GUIContent(
                    "参照中のEasy Carry System",
                    "現在このアイテムが参照しているEasy Carry Systemです。クリックするとHierarchyで選択します。");
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUI.ObjectField(rect, label, easyCarrySystemObject, typeof(GameObject), true);
                }

                if (easyCarrySystemObject != null)
                {
                    var clickableRect = EditorGUI.IndentedRect(rect);
                    clickableRect.xMin += EditorGUIUtility.labelWidth;
                    EditorGUIUtility.AddCursorRect(clickableRect, MouseCursor.Link);

                    var currentEvent = Event.current;
                    if (currentEvent.type == EventType.MouseDown
                        && currentEvent.button == 0
                        && clickableRect.Contains(currentEvent.mousePosition))
                    {
                        Selection.activeObject = easyCarrySystemObject;
                        EditorGUIUtility.PingObject(easyCarrySystemObject);
                        currentEvent.Use();
                    }
                }
            }

            EditorGUILayout.Space(2f);
        }

        internal const string SystemParentName = "EasyCarrySystem";

        internal static Transform GetOrCreateSystemParent(Transform avatarRoot)
        {
            var existing = avatarRoot.Find(SystemParentName);
            if (existing != null)
            {
                if (!existing.gameObject.activeSelf || existing.CompareTag("EditorOnly")
                    || existing.GetComponents<Component>().Length != 1)
                {
                    Debug.LogError("アバター直下のEasyCarrySystemは、有効でEditorOnlyではないEmptyにしてください。", existing);
                    return null;
                }

                return existing;
            }

            var container = new GameObject(SystemParentName);
            container.transform.SetParent(avatarRoot, false);
            Undo.RegisterCreatedObjectUndo(container, "Create Easy Carry System Parent");
            return container.transform;
        }

        private static GameObject throwOptionPrefab;

        private static RuntimeAnimatorController GetThrowOptionController()
        {
            if (throwOptionPrefab == null)
            {
                var path = EasyCarrySystemPackageAssets.GetAssetPath("Prefabs/Base/EasyCarrySystem_ThrowOption.prefab");
                throwOptionPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }

            var source = throwOptionPrefab != null ? throwOptionPrefab.GetComponent<ModularAvatarMergeAnimator>() : null;
            return source != null ? source.animator : null;
        }

        internal static bool HasThrowOption(Transform avatarRoot)
        {
            var controller = GetThrowOptionController();
            if (avatarRoot == null || controller == null)
                return false;

            foreach (var merge in avatarRoot.GetComponentsInChildren<ModularAvatarMergeAnimator>(true))
            {
                if (merge.animator == controller
                    && !IsInEditorOnlyHierarchy(merge.transform, avatarRoot)
                    && EasyCarrySystemGestureCheckerEditorUtility.ResolveAvatarRoot(merge.transform) == avatarRoot)
                    return true;
            }

            return false;
        }

        internal static void DrawMissingThrowOptionSection(EasyCarrySystemItemReference targets)
        {
            if (GetEditorOnlyState(targets) == EasyCarrySystemEditorOnlyState.Both)
                return;

            var avatarRoot = EasyCarrySystemSetupEditorUtility.IsUnderAvatar(targets.gameObject)
                ? EasyCarrySystemGestureCheckerEditorUtility.ResolveAvatarRoot(targets.transform) : null;
            if (HasThrowOption(avatarRoot))
                return;

            if (GetThrowOptionController() == null)
            {
                EditorGUILayout.HelpBox("ThrowOptionのPrefabまたはAnimatorが見つかりません。", MessageType.Error);
                return;
            }

            EditorGUILayout.HelpBox(
                avatarRoot != null
                    ? "このアバターに投擲に必要なThrowOptionがありません。ビルド前に生成してください。"
                    : "ThrowOptionを生成するには、アイテムをVRC Avatar Descriptorが付いたアバターの子階層に配置してください。",
                MessageType.Warning);
            using (new EditorGUI.DisabledScope(Application.isPlaying || avatarRoot == null || !targets.gameObject.scene.IsValid()))
            using (new HorizontalMarginScope())
            {
                if (!GUILayout.Button("ThrowOptionを生成"))
                    return;

                var parent = GetOrCreateSystemParent(avatarRoot);
                if (parent == null)
                    return;

                var instance = PrefabUtility.InstantiatePrefab(throwOptionPrefab, parent) as GameObject;
                if (instance != null)
                    Undo.RegisterCreatedObjectUndo(instance, "Create Easy Carry System ThrowOption");
                else
                    Debug.LogError("ThrowOptionを生成できませんでした。", targets);

                GUIUtility.ExitGUI();
            }
        }

        internal static void DrawMissingMenuRootSection(EasyCarrySystemItemReference targets)
        {
            if (targets == null
                || EasyCarrySystemGestureCheckerEditorUtility.FindMenuRootFor(targets) != null)
            {
                return;
            }

            var underAvatar = EasyCarrySystemSetupEditorUtility.IsUnderAvatar(targets.gameObject);
            EditorGUILayout.HelpBox(
                underAvatar
                    ? "このアバターにEasy Carry Systemの共有メニューがありません。ビルド前に生成してください。"
                    : "共有メニューを生成するには、アイテムをVRC Avatar Descriptorが付いたアバターの子階層に配置してください。",
                MessageType.Warning);
            using (new EditorGUI.DisabledScope(Application.isPlaying || !underAvatar))
            using (new HorizontalMarginScope())
            {
                if (!GUILayout.Button("共有メニューを生成"))
                {
                    return;
                }

                var menuRoot = EasyCarrySystemGestureCheckerEditorUtility.EnsureMenuRootFor(targets);
                if (menuRoot == null)
                {
                    Debug.LogError("Easy Carry Systemの共有メニューを生成できませんでした。", targets);
                }
                else
                {
                    Debug.Log("Easy Carry Systemの共有メニューを生成しました。", menuRoot);
                }

                GUIUtility.ExitGUI();
            }
        }

        internal static void DrawDuplicateSlotError(EasyCarrySystemItemReference targets)
        {
            if (targets == null)
            {
                return;
            }

            if (GetEditorOnlyState(targets) == EasyCarrySystemEditorOnlyState.Both)
            {
                return;
            }

            var avatarRoot = EasyCarrySystemGestureCheckerEditorUtility.ResolveAvatarRoot(targets.transform);
            if (avatarRoot == null)
            {
                return;
            }

            var duplicatePaths = new List<string>();
            foreach (var candidate in avatarRoot.GetComponentsInChildren<EasyCarrySystemItemReference>(true))
            {
                if (candidate == null
                    || candidate.CISlot != targets.CISlot
                    || GetEditorOnlyState(candidate) == EasyCarrySystemEditorOnlyState.Both)
                {
                    continue;
                }

                var itemPath = AnimationUtility.CalculateTransformPath(candidate.transform, avatarRoot);
                duplicatePaths.Add(string.IsNullOrEmpty(itemPath) ? candidate.name : itemPath);
            }

            if (duplicatePaths.Count < 2)
            {
                return;
            }

            DrawInspectorError(
                $"エラー: アイテムスロット {targets.CISlot:00} が重複しています。別のスロットを選択してください。\n"
                + "重複しているアイテム:\n- "
                + string.Join("\n- ", duplicatePaths));
        }

        internal static void DrawEditorOnlyStateError(EasyCarrySystemItemReference targets)
        {
            switch (GetEditorOnlyState(targets))
            {
                case EasyCarrySystemEditorOnlyState.ItemOnly:
                    DrawInspectorError(
                        "エラー: 制御対象アイテムだけがEditorOnlyです。"
                        + "生成されたEasy Carry SystemもEditorOnlyにしてください。");
                    break;
                case EasyCarrySystemEditorOnlyState.GeneratedSystemOnly:
                    DrawInspectorError(
                        "エラー: 生成されたEasy Carry SystemだけがEditorOnlyです。"
                        + "制御対象アイテムもEditorOnlyにするか、両方からEditorOnlyを外してください。");
                    break;
            }
        }

        internal static EasyCarrySystemEditorOnlyState GetEditorOnlyState(
            EasyCarrySystemItemReference targets)
        {
            if (targets == null)
            {
                return EasyCarrySystemEditorOnlyState.None;
            }

            var avatarRoot = EasyCarrySystemGestureCheckerEditorUtility.ResolveAvatarRoot(targets.transform);
            var itemIsEditorOnly = IsInEditorOnlyHierarchy(targets.transform, avatarRoot);
            var generatedSystemIsEditorOnly = targets.GeneratedEasyCarrySystem != null
                && IsInEditorOnlyHierarchy(targets.GeneratedEasyCarrySystem.transform, avatarRoot);

            if (itemIsEditorOnly && generatedSystemIsEditorOnly)
            {
                return EasyCarrySystemEditorOnlyState.Both;
            }

            if (itemIsEditorOnly)
            {
                return EasyCarrySystemEditorOnlyState.ItemOnly;
            }

            return generatedSystemIsEditorOnly
                ? EasyCarrySystemEditorOnlyState.GeneratedSystemOnly
                : EasyCarrySystemEditorOnlyState.None;
        }

        internal static bool IsInEditorOnlyHierarchy(Transform target, Transform avatarRoot)
        {
            for (var current = target; current != null; current = current.parent)
            {
                if (current.gameObject.CompareTag("EditorOnly"))
                {
                    return true;
                }

                if (current == avatarRoot)
                {
                    break;
                }
            }

            return false;
        }

        internal static void DrawInspectorError(string message)
        {
            var errorStyle = CreateReadableStyle(EditorStyles.wordWrappedLabel);
            errorStyle.fontStyle = FontStyle.Bold;
            errorStyle.normal.textColor = Color.red;

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField(message, errorStyle);
        }

        private static void ApplyComponentIcon()
        {
            if (componentIconApplied || EditorApplication.timeSinceStartup < nextComponentIconLoadTime)
            {
                return;
            }

            nextComponentIconLoadTime = EditorApplication.timeSinceStartup + 1d;
            if (easyCarrySystemComponentIcon == null)
            {
                easyCarrySystemComponentIcon =
                    EasyCarrySystemPackageAssets.LoadAsset<Texture2D>(ComponentIconRelativePath);
            }

            if (easyCarrySystemComponentIcon == null)
            {
                return;
            }

            var itemReferenceScript =
                EasyCarrySystemPackageAssets.LoadAsset<MonoScript>(ItemReferenceScriptRelativePath);
            if (itemReferenceScript == null)
            {
                return;
            }

            EditorGUIUtility.SetIconForObject(itemReferenceScript, easyCarrySystemComponentIcon);
            componentIconApplied = true;
        }

        internal static void DrawSectionHeader(string title)
        {
            var style = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 13,
                padding = new RectOffset(6, 6, 4, 4),
            };

            var rect = EditorGUILayout.GetControlRect(false, 25f);
            EditorGUI.DrawRect(rect, new Color(0.16f, 0.16f, 0.16f, 1f));
            EditorGUI.LabelField(rect, title, style);
        }

        internal static void DrawSectionDescription(string description)
        {
            EditorGUILayout.LabelField(
                description,
                CreateReadableStyle(EditorStyles.wordWrappedMiniLabel));
            EditorGUILayout.Space(3f);
        }

        internal static GUIStyle CreateReadableStyle(GUIStyle baseStyle)
        {
            var style = new GUIStyle(baseStyle);
            var buttonFontSize = GUI.skin.button.fontSize > 0
                ? GUI.skin.button.fontSize
                : 12;
            style.fontSize = Mathf.Max(style.fontSize, buttonFontSize);
            return style;
        }

        internal static void CollapseEasyCarrySystemHierarchy(EasyCarrySystemItemReference targets)
        {
            var easyCarrySystemObject = targets != null ? targets.GeneratedEasyCarrySystem : null;
            if (easyCarrySystemObject == null || SceneHierarchyWindowType == null
                || SetExpandedRecursiveMethod == null)
            {
                return;
            }

            EditorApplication.delayCall += () =>
            {
                if (easyCarrySystemObject == null)
                {
                    return;
                }

                foreach (var hierarchyWindow in Resources.FindObjectsOfTypeAll(SceneHierarchyWindowType))
                {
                    SetExpandedRecursiveMethod.Invoke(
                        hierarchyWindow,
                        new object[] { easyCarrySystemObject.GetInstanceID(), false });
                }
            };
        }

        internal static void PrepareForSlotReplacement(EasyCarrySystemItemReference targets)
        {
            if (targets == null)
            {
                return;
            }

            Undo.RecordObject(targets, "Prepare Easy Carry System Slot Replacement");
            foreach (var attachPointName in AttachPointNames)
            {
                targets.SetAttachPointEditing(attachPointName, false);
                DestroyEditObjects(targets, attachPointName);
            }

            targets.SetCIItemSizeEditing(false);
            targets.SetCIItemSizeContactEditing(false);
            targets.SetCIInputContactEditing(false);
            targets.SetCIOutputContactEditing(false);
            SetItemOutputContactVisibility(targets, false);
            foreach (var contactName in ContactNames)
            {
                targets.SetContactEditing(contactName, false);
            }

            EditorUtility.SetDirty(targets);
            UnlockInspector();
        }

        internal static Transform GetItemContactGroupPrimary(EasyCarrySystemItemReference targets, bool input)
        {
            if (targets == null || targets.EasyCarrySystemRoot == null)
            {
                return null;
            }

            var contactNames = input ? ItemInputContactNames : ItemOutputContactNames;
            return FindChildRecursive(targets.EasyCarrySystemRoot, contactNames[0]);
        }

        internal static void SetItemOutputContactVisibility(
            EasyCarrySystemItemReference targets,
            bool visible)
        {
            if (targets == null || targets.EasyCarrySystemRoot == null)
            {
                return;
            }

            foreach (var contactName in ItemOutputContactNames)
            {
                var contactTransform = FindChildRecursive(targets.EasyCarrySystemRoot, contactName);
                if (contactTransform == null || contactTransform.gameObject.activeSelf == visible)
                {
                    continue;
                }

                contactTransform.gameObject.SetActive(visible);
                EditorUtility.SetDirty(contactTransform.gameObject);
            }
        }
        internal static bool IsItemContactGroupSelection(EasyCarrySystemItemReference targets, bool input, Transform selected)
        {
            if (targets == null || targets.EasyCarrySystemRoot == null || selected == null)
            {
                return false;
            }

            var contactNames = input ? ItemInputContactNames : ItemOutputContactNames;
            foreach (var contactName in contactNames)
            {
                if (FindChildRecursive(targets.EasyCarrySystemRoot, contactName) == selected)
                {
                    return true;
                }
            }

            return false;
        }

        internal static void SyncItemContactGroupTransforms(EasyCarrySystemItemReference targets)
        {
            if (targets == null || targets.EasyCarrySystemRoot == null)
            {
                return;
            }

            SetItemOutputContactVisibility(targets, targets.CIOutputContactEditing);

            if (targets.CIInputContactEditing)
            {
                SyncItemContactGroupTransform(targets, true);
            }

            if (targets.CIOutputContactEditing)
            {
                SyncItemContactGroupTransform(targets, false);
            }
        }

        internal static void SyncItemContactGroupTransform(EasyCarrySystemItemReference targets, bool input)
        {
            var primary = GetItemContactGroupPrimary(targets, input);
            if (primary == null)
            {
                return;
            }

            var contactNames = input ? ItemInputContactNames : ItemOutputContactNames;
            for (var index = 1; index < contactNames.Length; index++)
            {
                var contactTransform = FindChildRecursive(targets.EasyCarrySystemRoot, contactNames[index]);
                if (contactTransform == null
                    || (Approximately(contactTransform.localPosition, primary.localPosition)
                        && Quaternion.Angle(contactTransform.localRotation, primary.localRotation) < 0.01f))
                {
                    continue;
                }

                Undo.RecordObject(contactTransform, input
                    ? "Sync Easy Carry System Input Contact Transform"
                    : "Sync Easy Carry System Output Contact Transform");
                contactTransform.localPosition = primary.localPosition;
                contactTransform.localRotation = primary.localRotation;
                PrefabUtility.RecordPrefabInstancePropertyModifications(contactTransform);
                EditorUtility.SetDirty(contactTransform);
            }
        }

        internal static void DrawAttachPointAdjustmentGuide(EasyCarrySystemItemReference target, string pointName,
            bool drawHeader = true)
        {
            if (drawHeader)
                EditorGUILayout.LabelField("装備位置の調整ガイド", new GUIStyle(EditorStyles.label) { fontStyle = FontStyle.Normal });
            var guide = target.GetAttachPointAdjustmentGuide(pointName);
            using (new AttachPointContentScope())
            {
                GUILayout.Label(string.IsNullOrWhiteSpace(guide) ? "空欄" : guide, new GUIStyle(EditorStyles.helpBox)
                {
                    font = EditorStyles.label.font,
                    fontSize = EditorStyles.label.fontSize,
                    fontStyle = FontStyle.Bold,
                    wordWrap = true,
                    richText = false,
                }, GUILayout.ExpandWidth(true));
            }
        }

        internal static void LockInspector()
        {
            // Buttons invoke this before changing Selection. Each Inspector has its own tracker;
            // sharedTracker can belong to a different Inspector than the one receiving input.
            var inspector = EditorWindow.focusedWindow;
            if (inspector == null || InspectorWindowType == null
                || !InspectorWindowType.IsInstanceOfType(inspector)
                || InspectorIsLockedProperty == null)
            {
                Debug.LogWarning("Easy Carry System: 操作中のInspectorを取得できないため、自動ロックできませんでした。");
                return;
            }

            try
            {
                if (!inspectorLockStates.ContainsKey(inspector))
                {
                    inspectorLockStates.Add(inspector, (bool)InspectorIsLockedProperty.GetValue(inspector));
                }

                InspectorIsLockedProperty.SetValue(inspector, true);
                inspector.Repaint();
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Easy Carry System: Inspectorのロックに失敗しました。{exception.Message}");
            }
        }

        internal static void UnlockInspector()
        {
            // Restore the windows captured at edit start, even when focus has moved to the Scene view.
            foreach (var entry in inspectorLockStates)
            {
                if (entry.Key == null) continue;
                try
                {
                    InspectorIsLockedProperty.SetValue(entry.Key, entry.Value);
                    entry.Key.Repaint();
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"Easy Carry System: Inspectorのロック状態を復元できませんでした。{exception.Message}");
                }
            }
            inspectorLockStates.Clear();
        }

        internal static void EnsureNumberedAttachPointListInitialized(EasyCarrySystemItemReference targets)
        {
            if (targets == null || targets.NumberedAttachPointListInitialized)
            {
                return;
            }

            var existingOrder = targets.GetNumberedAttachPointOrder();
            if (existingOrder.Length > 0)
            {
                targets.SetNumberedAttachPointOrder(existingOrder);
            }
            else
            {
                var count = 0;
                for (var index = 0; index < NumberedAttachPointNames.Length; index++)
                {
                    if (IsNumberedAttachPointAssigned(targets, NumberedAttachPointNames[index]))
                    {
                        count = index + 1;
                    }
                }

                targets.InitializeNumberedAttachPointList(count);
            }
            PrefabUtility.RecordPrefabInstancePropertyModifications(targets);
            EditorUtility.SetDirty(targets);
        }

        internal static string GetNumberedAttachPointDisplayName(
            EasyCarrySystemItemReference target, int attachPointIndex)
        {
            if (target == null || attachPointIndex < 0 || attachPointIndex >= NumberedAttachPointNames.Length)
                return GetNumberedAttachPointDisplayName(attachPointIndex);
            var customName = target.ItemSettings.AttachPoints[attachPointIndex + 2].DisplayName;
            if (string.IsNullOrWhiteSpace(customName)) return GetNumberedAttachPointDisplayName(attachPointIndex);
            return attachPointIndex == 0 ? $"{customName.Trim()}（初期）" : customName.Trim();
        }

        internal static string GetNumberedAttachPointDisplayName(int attachPointIndex)
        {
            return attachPointIndex == 0
                ? "初期位置"
                : $"追加位置{attachPointIndex}";
        }

        internal static void SyncNumberedAttachPointAvailability(EasyCarrySystemItemReference targets, bool recordUndo)
        {
            if (targets == null)
            {
                return;
            }

            EnsureNumberedAttachPointListInitialized(targets);
            for (var index = 0; index < NumberedAttachPointNames.Length; index++)
            {
                var attachPointName = NumberedAttachPointNames[index];
                var available = targets.IsNumberedAttachPointEnabled(index)
                    && IsNumberedAttachPointAssigned(targets, attachPointName);
                SetAttachPointAvailability(targets, attachPointName, available, recordUndo);
            }

            SyncParameterLocalOnly(targets, recordUndo);
        }

        internal static void PrepareForAvatarBuild(EasyCarrySystemItemReference targets)
        {
            if (targets == null)
            {
                return;
            }

            // Output contacts are visible only while authoring and must never leak into a build.
            SetItemOutputContactVisibility(targets, false);
            SetCIEditRootOriginConstraintEnabled(targets, true, false);
            SyncAllAttachmentMethodComponents(targets, false);
            SyncNumberedAttachPointAvailability(targets, false);

            foreach (var attachPointName in NumberedAttachPointNames)
            {
                if (targets.GetAttachPointMethod(attachPointName) != EasyCarrySystemAttachPointMethod.ParentConstraint)
                {
                    continue;
                }

                var boneProxy = FindChildRecursive(targets.EasyCarrySystemRoot, attachPointName)
                    ?.GetComponent<ModularAvatarBoneProxy>();
                if (boneProxy != null)
                {
                    UnityEngine.Object.DestroyImmediate(boneProxy);
                }
            }
        }

        internal static void SyncAllAttachmentMethodComponents(EasyCarrySystemItemReference targets, bool recordUndo)
        {
            if (targets == null)
            {
                return;
            }

            foreach (var attachPointName in AttachPointNames)
            {
                var attachPoint = FindChildRecursive(targets.EasyCarrySystemRoot, attachPointName);
                if (attachPoint == null)
                {
                    continue;
                }

                var usesBoneProxy = UsesBoneProxy(targets, attachPointName);
                SetComponentEnabled(attachPoint.GetComponent<ModularAvatarBoneProxy>(), usesBoneProxy, recordUndo);
                SetComponentEnabled(FindVrcParentConstraint(attachPoint), !usesBoneProxy, recordUndo);
                SyncAttachPointScale(targets, attachPointName, recordUndo);
            }
        }

        private static bool scaleLinkRefreshQueued;

        private static void QueueScaleLinkRefresh()
        {
            if (scaleLinkRefreshQueued || EditorApplication.isPlayingOrWillChangePlaymode) return;
            scaleLinkRefreshQueued = true;
            EditorApplication.delayCall += RefreshSceneScaleLinks;
        }

        private static void RefreshSceneScaleLinks()
        {
            scaleLinkRefreshQueued = false;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            foreach (var target in UnityEngine.Object.FindObjectsOfType<EasyCarrySystemItemReference>(true))
            {
                if (EditorUtility.IsPersistent(target) || !target.gameObject.scene.IsValid()
                    || UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(target.gameObject.scene)) continue;
                foreach (var pointName in NumberedAttachPointNames)
                    SyncAttachPointScale(target, pointName, false);
            }
        }

        internal static string RepairAndValidateScaleLinksForBuild(EasyCarrySystemItemReference target)
        {
            foreach (var pointName in NumberedAttachPointNames)
            {
                SyncAttachPointScale(target, pointName, false, true);
                if (UsesBoneProxy(target, pointName)) continue;
                var owner = FindSourceItem(GetAttachPointReference(target, pointName));
                if (owner == null) continue;
                var expected = owner.GeneratedEasyCarrySystem != null
                    ? FindChildRecursive(owner.EasyCarrySystemRoot, "CI_Root") : null;
                var point = FindChildRecursive(target.EasyCarrySystemRoot, pointName);
                var constraint = FindVrcScaleConstraint(point);
                if (owner == target || expected == null || constraint == null
                    || owner.gameObject.scene != target.gameObject.scene
                    || GetEditorOnlyState(owner) != EasyCarrySystemEditorOnlyState.None
                    || HasScaleDependency(owner, target, new HashSet<int>()))
                    return $"{target.name} / {pointName}: 追従先ECSのCI_Rootを解決できません（参照欠落・ビルド除外・循環参照を確認してください）。";
                var serialized = new SerializedObject(constraint);
                if (serialized.FindProperty("m_Enabled")?.boolValue != true
                    || serialized.FindProperty(SourceTransformPath)?.objectReferenceValue != expected)
                    return $"{target.name} / {pointName}: Scale ConstraintのCI_Root参照を修復できませんでした。";
            }
            return null;
        }

        internal static void SyncAttachPointScale(EasyCarrySystemItemReference target, string pointName,
            bool recordUndo, bool forBuild = false)
        {
            if (target == null || target.EasyCarrySystemRoot == null || (!forBuild && Application.isPlaying)) return;
            var point = FindChildRecursive(target.EasyCarrySystemRoot, pointName);
            var constraint = FindVrcScaleConstraint(point);
            if (constraint == null) return;

            Transform source = null;
            if (!UsesBoneProxy(target, pointName))
            {
                var owner = FindSourceItem(GetAttachPointReference(target, pointName));
                if (owner != null && owner != target && owner.gameObject.scene == target.gameObject.scene
                    && owner.GeneratedEasyCarrySystem != null
                    && GetEditorOnlyState(owner) == EasyCarrySystemEditorOnlyState.None
                    && !HasScaleDependency(owner, target, new HashSet<int>()))
                {
                    source = FindChildRecursive(owner.EasyCarrySystemRoot, "CI_Root");
                }
            }

            var serialized = new SerializedObject(constraint);
            var wasEnabled = serialized.FindProperty("m_Enabled")?.boolValue == true;
            SetConstraintSourceTransform(constraint, source, recordUndo);
            SetComponentEnabled(constraint, source != null, recordUndo);
            if (wasEnabled && source == null && point.localScale != Vector3.one)
            {
                if (recordUndo) Undo.RecordObject(point, "Reset AP Scale");
                point.localScale = Vector3.one;
                PrefabUtility.RecordPrefabInstancePropertyModifications(point);
                EditorUtility.SetDirty(point);
            }
        }

        private static EasyCarrySystemItemReference FindSourceItem(Transform source)
        {
            return source != null ? source.GetComponentInParent<EasyCarrySystemItemReference>(true) : null;
        }

        private static bool HasScaleDependency(EasyCarrySystemItemReference item,
            EasyCarrySystemItemReference destination, HashSet<int> visited)
        {
            if (item == destination) return true;
            if (item == null || !visited.Add(item.GetInstanceID())) return false;
            foreach (var pointName in NumberedAttachPointNames)
            {
                if (UsesBoneProxy(item, pointName)) continue;
                var owner = FindSourceItem(GetAttachPointReference(item, pointName));
                if (HasScaleDependency(owner, destination, visited)) return true;
            }
            return false;
        }

        internal static bool EnsureMenuObjectReferences(EasyCarrySystemItemReference targets)
        {
            if (targets == null)
            {
                return false;
            }

            var slot = Mathf.Clamp(targets.CISlot, 0, 15);
            var settingsRoot = IsTransformUnder(targets.MenuSettingsRoot, targets.EasyCarrySystemRoot)
                ? targets.MenuSettingsRoot
                : FindChildRecursive(targets.EasyCarrySystemRoot, $"アイテムスロット_{slot:00}_設定");
            settingsRoot ??= FindChildRecursiveByNamePattern(targets.EasyCarrySystemRoot, "アイテムスロット_", "_設定");

            if (targets.MenuSettingsRoot != settingsRoot)
            {
                targets.SetMenuSettingsRoot(settingsRoot);
                PrefabUtility.RecordPrefabInstancePropertyModifications(targets);
                EditorUtility.SetDirty(targets);
            }

            return settingsRoot != null;
        }

        internal static bool ResetMenuDisplayName(EasyCarrySystemItemReference targets)
        {
            if (targets == null
                || targets.GeneratedEasyCarrySystem == null
                || !EnsureMenuObjectReferences(targets)
                || targets.MenuSettingsRoot == null)
            {
                return false;
            }

            var menuSettingsRoot = targets.MenuSettingsRoot;
            var itemObjectName = targets.gameObject.name;
            if (menuSettingsRoot.name == itemObjectName)
            {
                return true;
            }

            Undo.RecordObject(menuSettingsRoot.gameObject, "Reset Easy Carry System Menu Display Name");
            menuSettingsRoot.name = itemObjectName;
            PrefabUtility.RecordPrefabInstancePropertyModifications(menuSettingsRoot.gameObject);
            EditorUtility.SetDirty(menuSettingsRoot.gameObject);
            return true;
        }

        internal static bool UsesBoneProxy(EasyCarrySystemItemReference targets, string attachPointName)
        {
            return !IsNumberedAttachPoint(attachPointName)
                || targets.GetAttachPointMethod(attachPointName) == EasyCarrySystemAttachPointMethod.BoneProxy;
        }

        internal static void HandleAttachPointTransformClipboardContext(
            Rect rect,
            EasyCarrySystemItemReference targets,
            string attachPointName)
        {
            var currentEvent = Event.current;
            if (currentEvent == null
                || currentEvent.type != EventType.ContextClick
                || !rect.Contains(currentEvent.mousePosition))
            {
                return;
            }

            var attachPoint = targets != null
                ? FindChildRecursive(targets.EasyCarrySystemRoot, attachPointName)
                : null;
            var menu = new GenericMenu();
            if (attachPoint != null)
            {
                menu.AddItem(new GUIContent("位置・回転をコピー"), false,
                    () => CopyAttachPointTransform(targets, attachPointName));
            }
            else
            {
                menu.AddDisabledItem(new GUIContent("位置・回転をコピー"));
            }

            if (attachPoint != null && hasAttachPointTransformClipboard)
            {
                menu.AddItem(new GUIContent("位置・回転をペースト"), false,
                    () => PasteAttachPointTransform(targets, attachPointName));
            }
            else
            {
                menu.AddDisabledItem(new GUIContent("位置・回転をペースト"));
            }

            menu.ShowAsContext();
            currentEvent.Use();
        }

        private static void CopyAttachPointTransform(
            EasyCarrySystemItemReference targets,
            string attachPointName)
        {
            var attachPoint = FindChildRecursive(targets.EasyCarrySystemRoot, attachPointName);
            if (attachPoint == null)
            {
                return;
            }

            if (UsesBoneProxy(targets, attachPointName))
            {
                attachPointClipboardPosition = attachPoint.localPosition;
                attachPointClipboardRotation = NormalizeEulerAngles(attachPoint.localEulerAngles);
            }
            else
            {
                attachPointClipboardPosition = targets.GetAttachPointPositionOffset(attachPointName);
                attachPointClipboardRotation = targets.GetAttachPointRotationOffset(attachPointName);
            }

            hasAttachPointTransformClipboard = true;
        }

        private static void PasteAttachPointTransform(
            EasyCarrySystemItemReference targets,
            string attachPointName)
        {
            if (!hasAttachPointTransformClipboard || targets == null)
            {
                return;
            }

            var attachPoint = FindChildRecursive(targets.EasyCarrySystemRoot, attachPointName);
            if (attachPoint == null)
            {
                return;
            }

            var undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName($"Paste {attachPointName} Transform");
            Undo.RecordObject(targets, $"Paste {attachPointName} Transform");

            if (UsesBoneProxy(targets, attachPointName))
            {
                Undo.RecordObject(attachPoint, $"Paste {attachPointName} Transform");
                attachPoint.localPosition = attachPointClipboardPosition;
                attachPoint.localRotation = Quaternion.Euler(attachPointClipboardRotation);
                PrefabUtility.RecordPrefabInstancePropertyModifications(attachPoint);
                EditorUtility.SetDirty(attachPoint);
            }
            else
            {
                targets.SetAttachPointOffsets(
                    attachPointName,
                    attachPointClipboardPosition,
                    attachPointClipboardRotation);
                ApplyAttachPointConstraintOffset(
                    attachPoint,
                    attachPointName,
                    attachPointClipboardPosition,
                    attachPointClipboardRotation);
            }

            EasyCarrySystemSlotEditorUtility.CaptureAndStoreSettings(targets);
            PrefabUtility.RecordPrefabInstancePropertyModifications(targets);
            EditorUtility.SetDirty(targets);
            Undo.CollapseUndoOperations(undoGroup);
            SceneView.RepaintAll();
        }

        private static void ApplyAttachPointConstraintOffset(
            Transform attachPoint,
            string attachPointName,
            Vector3 position,
            Vector3 rotation)
        {
            var constraint = FindVrcParentConstraint(attachPoint);
            if (constraint == null)
            {
                return;
            }

            var serializedConstraint = new SerializedObject(constraint);
            var positionProperty = serializedConstraint.FindProperty(SourcePositionOffsetPath);
            var rotationProperty = serializedConstraint.FindProperty(SourceRotationOffsetPath);
            if (positionProperty == null || rotationProperty == null)
            {
                return;
            }

            Undo.RecordObject(constraint, $"Paste {attachPointName} Transform");
            positionProperty.vector3Value = position;
            rotationProperty.vector3Value = rotation;
            serializedConstraint.ApplyModifiedProperties();
            PrefabUtility.RecordPrefabInstancePropertyModifications(constraint);
            EditorUtility.SetDirty(constraint);
        }

        internal static bool IsAttachPointAssigned(EasyCarrySystemItemReference targets, string attachPointName)
        {
            if (!IsNumberedAttachPoint(attachPointName))
            {
                return FindChildRecursive(targets.EasyCarrySystemRoot, attachPointName) != null;
            }

            return IsNumberedAttachPointAssigned(targets, attachPointName);
        }

        internal static Transform GetAttachPointReference(EasyCarrySystemItemReference targets, string attachPointName)
        {
            switch (attachPointName)
            {
                case "AP_Hand_L": return targets.APHandL;
                case "AP_Hand_R": return targets.APHandR;
                case "AP_00": return targets.AP00;
                case "AP_01": return targets.AP01;
                case "AP_02": return targets.AP02;
                case "AP_03": return targets.AP03;
                case "AP_04": return targets.AP04;
                case "AP_05": return targets.AP05;
                case "AP_06": return targets.AP06;
                default: return null;
            }
        }

        internal static Transform FindChildRecursive(Transform parent, string childName)
        {
            if (parent == null)
            {
                return null;
            }

            for (var index = 0; index < parent.childCount; index++)
            {
                var child = parent.GetChild(index);
                if (child.name == childName)
                {
                    return child;
                }

                var found = FindChildRecursive(child, childName);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        internal static Transform FindDirectChild(Transform parent, string childName)
        {
            if (parent == null)
            {
                return null;
            }

            for (var index = 0; index < parent.childCount; index++)
            {
                var child = parent.GetChild(index);
                if (child.name == childName)
                {
                    return child;
                }
            }

            return null;
        }

        internal static Component FindVrcParentConstraint(Transform targetTransform)
        {
            if (targetTransform == null)
            {
                return null;
            }

            foreach (var component in targetTransform.GetComponents<Component>())
            {
                if (component == null || !component.GetType().Name.Contains("ParentConstraint"))
                {
                    continue;
                }

                var serializedComponent = new SerializedObject(component);
                if (serializedComponent.FindProperty(SourceTransformPath) != null)
                {
                    return component;
                }
            }

            return null;
        }

        internal static Component FindVrcScaleConstraint(Transform targetTransform)
        {
            if (targetTransform == null)
            {
                return null;
            }

            foreach (var component in targetTransform.GetComponents<Component>())
            {
                if (component == null || !component.GetType().Name.Contains("ScaleConstraint"))
                {
                    continue;
                }

                var serializedComponent = new SerializedObject(component);
                if (serializedComponent.FindProperty(SourceTransformPath) != null)
                {
                    return component;
                }
            }

            return null;
        }

        internal static void SetConstraintSourceTransform(
            Component constraint,
            Transform sourceTransform,
            bool recordUndo)
        {
            if (constraint == null)
            {
                return;
            }

            var serializedConstraint = new SerializedObject(constraint);
            var sourceProperty = serializedConstraint.FindProperty(SourceTransformPath);
            if (sourceProperty == null || sourceProperty.objectReferenceValue == sourceTransform)
            {
                return;
            }

            if (recordUndo)
            {
                Undo.RecordObject(constraint, "Set Constraint Source");
            }

            sourceProperty.objectReferenceValue = sourceTransform;
            if (recordUndo)
            {
                serializedConstraint.ApplyModifiedProperties();
            }
            else
            {
                serializedConstraint.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.RecordPrefabInstancePropertyModifications(constraint);
            EditorUtility.SetDirty(constraint);
        }

        internal static Component FindContactComponent(Transform targetTransform, string typeName)
        {
            if (targetTransform == null)
            {
                return null;
            }

            Component fallback = null;
            foreach (var component in targetTransform.GetComponents<Component>())
            {
                if (!HasContactShapeProperties(component))
                {
                    continue;
                }

                fallback ??= component;
                if (component.GetType().Name.Contains(typeName))
                {
                    return component;
                }
            }

            return fallback;
        }

        internal static void SetMainConstraintSourceWeights(
            Transform root,
            string activeSourceName,
            bool recordUndo = true)
        {
            var mainConst = FindChildRecursive(root, "CI_MainConst");
            if (mainConst == null)
            {
                return;
            }

            SetConstraintSourceWeights(
                FindVrcParentConstraint(mainConst), activeSourceName, recordUndo);
            SetConstraintSourceWeights(
                FindVrcScaleConstraint(mainConst), activeSourceName, recordUndo);
        }

        internal static void SetCIEditRootOriginConstraintEnabled(
            EasyCarrySystemItemReference targets,
            bool enabled,
            bool recordUndo = false)
        {
            var ciRoot = FindChildRecursive(targets?.EasyCarrySystemRoot, "CI_Root");
            SetComponentEnabled(FindVrcParentConstraint(ciRoot), enabled, recordUndo);
        }

        private static void SetConstraintSourceWeights(
            Component constraint,
            string activeSourceName,
            bool recordUndo)
        {
            if (constraint == null)
            {
                return;
            }

            var activeIndex = -1;
            var serializedConstraint = new SerializedObject(constraint);
            for (var index = 0; index < 16; index++)
            {
                var sourceProperty = serializedConstraint.FindProperty($"Sources.source{index}.SourceTransform");
                var source = sourceProperty?.objectReferenceValue as Transform;
                if (!string.IsNullOrEmpty(activeSourceName) && source != null && source.name == activeSourceName)
                {
                    activeIndex = index;
                }
            }

            if (recordUndo)
            {
                Undo.RecordObject(constraint, "Set CI_MainConst Weights");
            }
            for (var index = 0; index < 16; index++)
            {
                var weight = serializedConstraint.FindProperty($"Sources.source{index}.Weight");
                if (weight != null)
                {
                    weight.floatValue = index == activeIndex ? 1f : 0f;
                }
            }

            if (recordUndo)
            {
                serializedConstraint.ApplyModifiedProperties();
                PrefabUtility.RecordPrefabInstancePropertyModifications(constraint);
            }
            else
            {
                serializedConstraint.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(constraint);
        }

        private static void ResetAllAttachPointsToAP00OnPlayMode(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingEditMode)
            {
                return;
            }

            var targets = Resources.FindObjectsOfTypeAll<EasyCarrySystemItemReference>();
            var undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Reset Easy Carry System Attach Points To AP 00");

            foreach (var target in targets)
            {
                if (target == null || EditorUtility.IsPersistent(target)
                    || !target.gameObject.scene.IsValid() || !target.gameObject.scene.isLoaded)
                {
                    continue;
                }

                SetMainConstraintSourceWeights(target.EasyCarrySystemRoot, "AP_00");
            }

            Undo.CollapseUndoOperations(undoGroup);
        }

        internal static Vector3 NormalizeEulerAngles(Vector3 eulerAngles)
        {
            return new Vector3(NormalizeAngle(eulerAngles.x), NormalizeAngle(eulerAngles.y), NormalizeAngle(eulerAngles.z));
        }

        internal static bool Approximately(Vector3 a, Vector3 b)
        {
            return Mathf.Approximately(a.x, b.x) && Mathf.Approximately(a.y, b.y) && Mathf.Approximately(a.z, b.z);
        }

        private static bool IsNumberedAttachPointAssigned(EasyCarrySystemItemReference targets, string attachPointName)
        {
            if (UsesBoneProxy(targets, attachPointName))
            {
                var boneProxy = FindChildRecursive(targets.EasyCarrySystemRoot, attachPointName)
                    ?.GetComponent<ModularAvatarBoneProxy>();
                return boneProxy != null && boneProxy.boneReference != HumanBodyBones.LastBone;
            }

            return GetAttachPointReference(targets, attachPointName) != null;
        }

        private static void SetAttachPointAvailability(EasyCarrySystemItemReference targets, string attachPointName,
            bool available, bool recordUndo)
        {
            var attachPoint = FindChildRecursive(targets.EasyCarrySystemRoot, attachPointName);
            if (attachPoint == null)
            {
                return;
            }

            var gameObject = attachPoint.gameObject;
            var desiredTag = available ? "Untagged" : "EditorOnly";
            if (gameObject.activeSelf == available && gameObject.CompareTag(desiredTag))
            {
                return;
            }

            if (recordUndo)
            {
                Undo.RecordObject(gameObject, $"Change {attachPointName} Availability");
            }

            gameObject.tag = desiredTag;
            gameObject.SetActive(available);
            PrefabUtility.RecordPrefabInstancePropertyModifications(gameObject);
            EditorUtility.SetDirty(gameObject);
        }

        private static void SyncParameterLocalOnly(EasyCarrySystemItemReference targets, bool recordUndo)
        {
            var parameters = targets.GeneratedEasyCarrySystem != null
                ? targets.GeneratedEasyCarrySystem.GetComponent<ModularAvatarParameters>()
                : null;
            if (parameters == null || parameters.parameters == null)
            {
                return;
            }

            var undoRecorded = false;
            var changed = false;
            for (var attachPointIndex = 0; attachPointIndex < ItemAttachedParameterNames.Length; attachPointIndex++)
            {
                var localOnly = !targets.IsNumberedAttachPointEnabled(attachPointIndex);
                for (var parameterIndex = 0; parameterIndex < parameters.parameters.Count; parameterIndex++)
                {
                    var parameter = parameters.parameters[parameterIndex];
                    if (parameter.isPrefix || parameter.nameOrPrefix != ItemAttachedParameterNames[attachPointIndex]
                        || parameter.localOnly == localOnly)
                    {
                        continue;
                    }

                    if (recordUndo && !undoRecorded)
                    {
                        Undo.RecordObject(parameters, "Update AP Parameter Sync");
                        undoRecorded = true;
                    }

                    parameter.localOnly = localOnly;
                    parameters.parameters[parameterIndex] = parameter;
                    changed = true;
                    break;
                }
            }

            if (changed)
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(parameters);
                EditorUtility.SetDirty(parameters);
            }
        }

        private static void SetComponentEnabled(Component component, bool enabled, bool recordUndo)
        {
            if (component == null)
            {
                return;
            }

            var serializedComponent = new SerializedObject(component);
            var enabledProperty = serializedComponent.FindProperty("m_Enabled");
            if (enabledProperty == null || enabledProperty.boolValue == enabled)
            {
                return;
            }

            if (recordUndo)
            {
                Undo.RecordObject(component, "Change Attach Point Component");
            }

            enabledProperty.boolValue = enabled;
            if (recordUndo)
            {
                serializedComponent.ApplyModifiedProperties();
            }
            else
            {
                serializedComponent.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            EditorUtility.SetDirty(component);
        }

        private static bool IsNumberedAttachPoint(string attachPointName)
        {
            return Array.IndexOf(NumberedAttachPointNames, attachPointName) >= 0;
        }

        private static bool HasContactShapeProperties(Component component)
        {
            if (component == null)
            {
                return false;
            }

            var serializedComponent = new SerializedObject(component);
            return serializedComponent.FindProperty(ContactShapeTypePath) != null
                && serializedComponent.FindProperty(ContactRadiusPath) != null;
        }

        private static void DestroyEditObjects(EasyCarrySystemItemReference targets, string attachPointName)
        {
            var editRoot = targets.GetAttachPointEditRoot(attachPointName)
                ?? FindDirectChild(targets.EasyCarrySystemRoot, $"__EasyCarrySystem_{attachPointName}_EditRoot");
            if (editRoot != null)
            {
                Undo.DestroyObjectImmediate(editRoot.gameObject);
            }

            targets.SetAttachPointEditObjects(attachPointName, null, null);
        }

        private static bool IsTransformUnder(Transform candidate, Transform parent)
        {
            return candidate != null && parent != null && candidate != parent && candidate.IsChildOf(parent);
        }

        private static Transform FindChildRecursiveByNamePattern(Transform parent, string prefix, string suffix)
        {
            if (parent == null)
            {
                return null;
            }

            for (var index = 0; index < parent.childCount; index++)
            {
                var child = parent.GetChild(index);
                if (child.name.StartsWith(prefix, StringComparison.Ordinal)
                    && child.name.EndsWith(suffix, StringComparison.Ordinal))
                {
                    return child;
                }

                var found = FindChildRecursiveByNamePattern(child, prefix, suffix);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static float NormalizeAngle(float angle)
        {
            angle %= 360f;
            if (angle > 180f)
            {
                angle -= 360f;
            }
            else if (angle < -180f)
            {
                angle += 360f;
            }

            return angle;
        }
    }
}
