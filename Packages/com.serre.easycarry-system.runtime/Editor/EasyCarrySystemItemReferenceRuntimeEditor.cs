using System.Collections.Generic;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;

namespace Serre.EasyCarrySystem.Editor
{
    [CustomEditor(typeof(EasyCarrySystemItemReference), true)]
    internal sealed class EasyCarrySystemItemReferenceRuntimeEditor : UnityEditor.Editor
    {
        private const string AuthoringEditorAssemblyQualifiedName =
            "Serre.EasyCarrySystem.Editor.EasyCarrySystemItemReferenceAuthoringEditor, " +
            "Serre.EasyCarrySystem.Authoring.Editor";

        private static int activeEditorCount;
        private static bool suppressSelectionChange;

        private readonly Dictionary<string, bool> foldouts = new Dictionary<string, bool>();
        private UnityEditor.Editor authoringEditor;
        private bool runtimePreviewEnabled;
        private Transform watchedContact;
        private Vector3 lastContactPosition;
        private Quaternion lastContactRotation;
        private double nextContactRepaint;

        private void OnEnable()
        {
            activeEditorCount++;
            if (activeEditorCount == 1)
            {
                EditorApplication.update += SyncEditHandles;
                Selection.selectionChanged += EndEditWhenSelectionLeaves;
            }

            if (target is EasyCarrySystemItemReference targets)
            {
                EasyCarrySystemSlotEditorUtility.MigrateOtherGrabSource(targets);
                EasyCarrySystemEditorSharedUtility.EnsureNumberedAttachPointListInitialized(targets);
                EasyCarrySystemEditorSharedUtility.SyncNumberedAttachPointAvailability(targets, false);
                EasyCarrySystemEditorSharedUtility.SyncAllAttachmentMethodComponents(targets, false);
            }
            Selection.selectionChanged += TrackContactSelection;
            TrackContactSelection();
        }

        private void OnDisable()
        {
            Selection.selectionChanged -= TrackContactSelection;
            StopContactTracking();
            DestroyAuthoringEditor();

            activeEditorCount = Mathf.Max(0, activeEditorCount - 1);
            if (activeEditorCount == 0)
            {
                EditorApplication.update -= SyncEditHandles;
                Selection.selectionChanged -= EndEditWhenSelectionLeaves;
            }
        }

        // This inspector hosts both Basic and Advanced. Observe only the selected
        // contact, without slowing down the actual Transform or group updates.
        private void TrackContactSelection()
        {
            StopContactTracking();
            var selected = Selection.activeTransform;
            if (Application.isPlaying || selected == null || !(target is EasyCarrySystemItemReference item)
                || item == null || !IsContactSelection(item, selected)) return;

            watchedContact = selected;
            lastContactPosition = selected.localPosition;
            lastContactRotation = selected.localRotation;
            nextContactRepaint = 0;
            EditorApplication.update += UpdateContactRepaint;
            SceneView.duringSceneGui += FlushContactOnMouseUp;
        }

        private void StopContactTracking()
        {
            EditorApplication.update -= UpdateContactRepaint;
            SceneView.duringSceneGui -= FlushContactOnMouseUp;
            watchedContact = null;
        }

        private void FlushContactOnMouseUp(SceneView view)
        {
            if (Event.current.rawType != EventType.MouseUp) return;
            nextContactRepaint = 0;
            UpdateContactRepaint();
        }

        private void UpdateContactRepaint()
        {
            if (watchedContact == null || Application.isPlaying)
            {
                StopContactTracking();
                return;
            }
            var now = EditorApplication.timeSinceStartup;
            if (now < nextContactRepaint) return;
            var position = watchedContact.localPosition;
            var rotation = watchedContact.localRotation;
            if (position.Equals(lastContactPosition) && rotation.Equals(lastContactRotation)) return;
            lastContactPosition = position;
            lastContactRotation = rotation;
            nextContactRepaint = now + 0.1;
            Repaint();
        }

        public override void OnInspectorGUI()
        {
            EasyCarrySystemSetupEditorUtility.DrawMissingItemConstraints(target as EasyCarrySystemItemReference);

            var authoringEditorType = ResolveAuthoringEditorType();
            if (authoringEditorType != null && !runtimePreviewEnabled)
            {
                DrawAuthoringInspector(authoringEditorType);
            }
            else
            {
                DrawRuntimeInspector();
            }

            if (authoringEditorType != null)
            {
                DrawRuntimePreviewSection();
            }
        }

        private void DrawRuntimeInspector()
        {
            var targets = (EasyCarrySystemItemReference)target;
            serializedObject.Update();
            EasyCarrySystemEditorSharedUtility.DrawRuntimeLogoHeader();
            EasyCarrySystemEditorSharedUtility.DrawMissingMenuRootSection(targets);
            EasyCarrySystemEditorSharedUtility.DrawEasyCarrySystemReference(targets);
            if (targets.EasyCarrySystemRoot == null)
            {
                EditorGUILayout.HelpBox("生成されたEasy Carry Systemがありません。Easy Carry System Setupを実行してください。", MessageType.Warning);
                var underAvatar = EasyCarrySystemSetupEditorUtility.IsUnderAvatar(targets.gameObject);
                if (!underAvatar)
                    EditorGUILayout.HelpBox(EasyCarrySystemSetupEditorUtility.AvatarRequiredMessage, MessageType.Warning);
                using (new EditorGUI.DisabledScope(Application.isPlaying || !underAvatar))
                {
                    if (GUILayout.Button("Easy Carry System Setup"))
                    {
                        EasyCarrySystemSetupEditorUtility.Setup(targets.gameObject);
                        GUIUtility.ExitGUI();
                    }
                }

                return;
            }

            if (EasyCarrySystemSlotEditorUtility.GetReleaseModeDefault(targets) == EasyCarrySystemSlotEditorUtility.ThrowReleaseMode)
                EasyCarrySystemEditorSharedUtility.DrawMissingThrowOptionSection(targets);

            EditorGUI.BeginChangeCheck();
            EasyCarrySystemEditorSharedUtility.DrawEditorOnlyStateError(targets);
            EasyCarrySystemEditorSharedUtility.DrawDuplicateSlotError(targets);
            EasyCarrySystemSlotEditorUtility.DrawSlotSelector(targets);
            DrawItemCollisionSection(targets);
            DrawHandSection(targets);
            DrawNumberedAttachPointSection(targets);

            serializedObject.ApplyModifiedProperties();
            if (EditorGUI.EndChangeCheck() && !Application.isPlaying)
            {
                EasyCarrySystemSlotEditorUtility.CaptureAndStoreSettings(targets);
            }
        }

        private static System.Type ResolveAuthoringEditorType()
        {
            return System.Type.GetType(AuthoringEditorAssemblyQualifiedName, false);
        }

        private void DrawAuthoringInspector(System.Type authoringEditorType)
        {
            if (authoringEditor == null
                || authoringEditor.target != target
                || authoringEditor.GetType() != authoringEditorType)
            {
                DestroyAuthoringEditor();
                authoringEditor = CreateEditor(target, authoringEditorType);
            }

            if (authoringEditor != null)
            {
                authoringEditor.OnInspectorGUI();
                return;
            }

            EditorGUILayout.HelpBox("Advanced版Inspectorを生成できませんでした。", MessageType.Error);
        }

        private void DrawRuntimePreviewSection()
        {
            EditorGUILayout.Space(8f);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EasyCarrySystemEditorSharedUtility.DrawSectionHeader("Basic版プレビュー");
                EasyCarrySystemEditorSharedUtility.DrawSectionDescription(
                    "Basic版のみを導入した環境でのコンポーネント表示を一時的に確認します。");

                var buttonLabel = runtimePreviewEnabled
                    ? "Advanced版に戻る"
                    : "Basic版プレビュー";
                if (GUILayout.Button(buttonLabel))
                {
                    runtimePreviewEnabled = !runtimePreviewEnabled;
                    if (runtimePreviewEnabled)
                    {
                        DestroyAuthoringEditor();
                    }

                    GUIUtility.ExitGUI();
                }
            }
        }

        private void DestroyAuthoringEditor()
        {
            if (authoringEditor == null)
            {
                return;
            }

            DestroyImmediate(authoringEditor);
            authoringEditor = null;
        }
        private void DrawItemCollisionSection(EasyCarrySystemItemReference targets)
        {
            EditorGUILayout.Space(8f);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EasyCarrySystemEditorSharedUtility.DrawSectionHeader("アイテムの当たり判定");
                EasyCarrySystemEditorSharedUtility.DrawSectionDescription(
                    "アイテムをつかむ範囲の位置と大きさを調整します。");

                DrawReadOnlyReference("参照オブジェクト", targets.CIItemSize);
                var editing = targets.CIItemSizeContactEditing;
                if (DrawEditButton(targets,
                        "当たり判定調整",
                        editing,
                        "アイテムの当たり判定位置、形状、サイズを調整します。"))
                {
                    ToggleItemCollisionEdit(targets);
                    GUIUtility.ExitGUI();
                }

                if (!editing || targets.CIItemSize == null)
                {
                    return;
                }

                EditorGUILayout.Space(3f);
                DrawContactShapeFields(
                    EasyCarrySystemEditorSharedUtility.FindContactComponent(targets.CIItemSize, "ContactSender"));
                DrawLocalTransformFields(targets.CIItemSize);
            }
        }

        private void DrawHandSection(EasyCarrySystemItemReference targets)
        {
            EditorGUILayout.Space(8f);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EasyCarrySystemEditorSharedUtility.DrawSectionHeader("手持ち位置");
                EasyCarrySystemEditorSharedUtility.DrawSectionDescription(
                    "左右の手で持ったときの位置を調整します。");

                DrawHandCard(targets, "AP_Hand_L", "左手", "右手から反転コピー");
                DrawHandCard(targets, "AP_Hand_R", "右手", "左手から反転コピー");
            }
        }

        private void DrawHandCard(EasyCarrySystemItemReference targets, string attachPointName, string label,
            string mirrorLabel)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
                    var mirrorButtonStyle = EasyCarrySystemEditorSharedUtility.CreateReadableStyle(
                        EditorStyles.miniButton);
                    using var disableMirror = new EditorGUI.DisabledScope(EasyCarrySystemEditorSharedUtility.AdjustmentBlocked(targets));
                    if (GUILayout.Button(new GUIContent(mirrorLabel,
                            "反対側の手の位置と回転をアバターRoot基準で反転し、この手へコピーします。"),
                            mirrorButtonStyle, GUILayout.Width(128f)))
                    {
                        var sourceName = attachPointName == "AP_Hand_L" ? "AP_Hand_R" : "AP_Hand_L";
                        var sourceLabel = sourceName == "AP_Hand_L" ? "左手" : "右手";
                        if (EditorUtility.DisplayDialog(
                                "反転コピーの確認",
                                $"{sourceLabel}から{label}へ反転コピーします。\n\n"
                                + $"{label}の手持ち位置・回転が上書きされます。実行しますか？",
                                "上書きしてコピー", "キャンセル"))
                        {
                            MirrorHandPosition(targets, sourceName);
                        }
                    }
                }

                var editing = targets.GetAttachPointEditing(attachPointName);
                if (DrawEditButton(targets, "位置調整", editing, "Scene上のギズモで手持ち位置を調整します。"))
                {
                    ToggleAttachPointEdit(targets, attachPointName);
                    GUIUtility.ExitGUI();
                }

                if (editing)
                {
                    DrawActiveAttachPointValues(targets, attachPointName);
                }
            }
        }

        private void DrawNumberedAttachPointSection(EasyCarrySystemItemReference targets)
        {
            EditorGUILayout.Space(8f);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EasyCarrySystemEditorSharedUtility.DrawSectionHeader(
                    $"装備位置リスト ({targets.NumberedAttachPointCount}/7)");
                EasyCarrySystemEditorSharedUtility.DrawSectionDescription(
                    "Authoring Toolsで登録された装備位置の位置調整ができます。");

                var order = targets.GetNumberedAttachPointOrder();
                if (order.Length == 0)
                {
                    EditorGUILayout.HelpBox("登録されている装備位置はありません。", MessageType.Info);
                    return;
                }

                foreach (var index in order)
                {
                    if (index < 0 || index >= EasyCarrySystemEditorSharedUtility.NumberedAttachPointNames.Length)
                    {
                        continue;
                    }

                    DrawNumberedAttachPointCard(targets,
                        EasyCarrySystemEditorSharedUtility.NumberedAttachPointNames[index]);
                }
            }
        }

        private void DrawNumberedAttachPointCard(EasyCarrySystemItemReference targets, string attachPointName)
        {
            var expanded = !foldouts.TryGetValue(attachPointName, out var value) || value;
            var attachPointIndex = System.Array.IndexOf(
                EasyCarrySystemEditorSharedUtility.NumberedAttachPointNames, attachPointName);
            var label = attachPointIndex >= 0
                ? EasyCarrySystemEditorSharedUtility.GetNumberedAttachPointDisplayName(targets, attachPointIndex)
                : attachPointName;

            using (new EasyCarrySystemEditorSharedUtility.HorizontalMarginScope())
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.ExpandWidth(true)))
                {
                    var rect = EditorGUILayout.GetControlRect(false, 24f);
                    var foldoutStyle = new GUIStyle(EditorStyles.foldout)
                    {
                        alignment = TextAnchor.MiddleLeft,
                        fontStyle = FontStyle.Bold,
                        fontSize = 13,
                        fixedHeight = 24f,
                        padding = new RectOffset(14, 4, 0, 0),
                    };
                    expanded = EditorGUI.Foldout(rect, expanded, label, true, foldoutStyle);
                    EasyCarrySystemEditorSharedUtility.HandleAttachPointTransformClipboardContext(
                        rect,
                        targets,
                        attachPointName);
                    foldouts[attachPointName] = expanded;
                    if (!expanded)
                    {
                        return;
                    }

                    using (new EasyCarrySystemEditorSharedUtility.AttachPointContentScope())
                    {
                        EasyCarrySystemEditorSharedUtility.DrawAttachPointAdjustmentGuide(targets, attachPointName);
                        DrawReadOnlyReference("参照先オブジェクト",
                            ResolveAttachPointReference(targets, attachPointName));
                        if (!EasyCarrySystemEditorSharedUtility.IsAttachPointAssigned(targets, attachPointName))
                        {
                            EditorGUILayout.HelpBox("この装備位置には接続先が設定されていません。", MessageType.Info);
                            return;
                        }

                        var editing = targets.GetAttachPointEditing(attachPointName);
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            GUILayout.Space(15f);
                            if (DrawEditButton(targets, "位置調整", editing, "Scene上のギズモで装備位置を調整します。"))
                            {
                                ToggleAttachPointEdit(targets, attachPointName);
                                GUIUtility.ExitGUI();
                            }
                        }

                        if (editing)
                        {
                            DrawActiveAttachPointValues(targets, attachPointName);
                        }
                    }
                }
            }
        }

        private static bool DrawEditButton(EasyCarrySystemItemReference targets, string label, bool editing, string tooltip)
        {
            var previousColor = GUI.color;
            if (editing)
            {
                GUI.color = new Color(0.55f, 1f, 0.55f);
            }

            bool clicked;
            using (new EditorGUI.DisabledScope(EasyCarrySystemEditorSharedUtility.AdjustmentBlocked(targets, editing)))
                clicked = GUILayout.Button(new GUIContent(label, tooltip), GUILayout.Height(22f));
            GUI.color = previousColor;
            return clicked;
        }

        private static void DrawReadOnlyReference(string label, Transform value)
        {
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.ObjectField(label, value, typeof(Transform), true);
            }
        }

        private static Transform ResolveAttachPointReference(
            EasyCarrySystemItemReference targets,
            string attachPointName)
        {
            var attachPoint = EasyCarrySystemEditorSharedUtility.FindChildRecursive(
                targets.EasyCarrySystemRoot, attachPointName);
            if (EasyCarrySystemEditorSharedUtility.UsesBoneProxy(targets, attachPointName))
            {
                var boneProxy = attachPoint != null
                    ? attachPoint.GetComponent<ModularAvatarBoneProxy>()
                    : null;
                if (boneProxy == null || boneProxy.boneReference == HumanBodyBones.LastBone)
                {
                    return null;
                }

                for (var current = attachPoint; current != null; current = current.parent)
                {
                    var animator = current.GetComponent<Animator>();
                    if (animator == null || !animator.isHuman)
                    {
                        continue;
                    }

                    var reference = animator.GetBoneTransform(boneProxy.boneReference);
                    if (reference != null && !string.IsNullOrEmpty(boneProxy.subPath))
                    {
                        reference = reference.Find(boneProxy.subPath);
                    }

                    return reference;
                }

                return null;
            }

            var referenceTransform = EasyCarrySystemEditorSharedUtility.GetAttachPointReference(
                targets, attachPointName);
            if (referenceTransform != null)
            {
                return referenceTransform;
            }

            var constraint = EasyCarrySystemEditorSharedUtility.FindVrcParentConstraint(attachPoint);
            var serializedConstraint = constraint != null ? new SerializedObject(constraint) : null;
            return serializedConstraint?.FindProperty(EasyCarrySystemEditorSharedUtility.SourceTransformPath)
                ?.objectReferenceValue as Transform;
        }

        private static void DrawLocalTransformFields(Transform value)
        {
            if (value == null)
            {
                return;
            }

            using (new EditorGUI.IndentLevelScope())
            {
                EditorGUI.BeginChangeCheck();
                var localPosition = EditorGUILayout.Vector3Field("位置", value.localPosition);
                var localRotation = EditorGUILayout.Vector3Field(
                    "回転",
                    EasyCarrySystemEditorSharedUtility.NormalizeEulerAngles(value.localEulerAngles));
                if (!EditorGUI.EndChangeCheck())
                {
                    return;
                }

                Undo.RecordObject(value, "Edit Easy Carry System Transform");
                value.localPosition = localPosition;
                value.localRotation = Quaternion.Euler(localRotation);
                PrefabUtility.RecordPrefabInstancePropertyModifications(value);
                EditorUtility.SetDirty(value);
            }
        }

        private static void DrawContactShapeFields(Component contact)
        {
            if (contact == null)
            {
                EditorGUILayout.HelpBox("VRC Contact Sender が見つかりません。", MessageType.Warning);
                return;
            }

            var serializedContact = new SerializedObject(contact);
            serializedContact.Update();
            var shapeType = serializedContact.FindProperty(EasyCarrySystemEditorSharedUtility.ContactShapeTypePath);
            var radius = serializedContact.FindProperty(EasyCarrySystemEditorSharedUtility.ContactRadiusPath);
            var height = serializedContact.FindProperty(EasyCarrySystemEditorSharedUtility.ContactHeightPath);
            var size = serializedContact.FindProperty(EasyCarrySystemEditorSharedUtility.ContactSizePath);
            if (shapeType == null || radius == null)
            {
                EditorGUILayout.HelpBox("Contactの形状プロパティが見つかりません。", MessageType.Warning);
                return;
            }

            using (new EditorGUI.IndentLevelScope())
            {
                EditorGUI.BeginChangeCheck();
                EditorGUILayout.PropertyField(shapeType, new GUIContent("形状タイプ"));
                var shapeName = string.Empty;
                if (shapeType.propertyType == SerializedPropertyType.Enum)
                {
                    var displayNames = shapeType.enumDisplayNames;
                    shapeName = displayNames != null && shapeType.enumValueIndex >= 0
                        && shapeType.enumValueIndex < displayNames.Length
                        ? displayNames[shapeType.enumValueIndex] : string.Empty;
                }
                var isBox = shapeName.Contains("Box") || shapeType.intValue == 2;
                var isCapsule = shapeName.Contains("Capsule") || shapeType.intValue == 1;
                if (isBox && size != null)
                {
                    EditorGUILayout.PropertyField(size, new GUIContent("サイズ"));
                }
                else
                {
                    EditorGUILayout.PropertyField(radius, new GUIContent("半径"));
                    if (isCapsule && height != null)
                    {
                        EditorGUILayout.PropertyField(height, new GUIContent("高さ"));
                    }
                }

                if (EditorGUI.EndChangeCheck())
                {
                    serializedContact.ApplyModifiedProperties();
                    PrefabUtility.RecordPrefabInstancePropertyModifications(contact);
                    EditorUtility.SetDirty(contact);
                }
            }
        }

        private static void DrawActiveAttachPointValues(EasyCarrySystemItemReference targets, string attachPointName)
        {
            EditorGUILayout.Space(3f);
            if (EasyCarrySystemEditorSharedUtility.UsesBoneProxy(targets, attachPointName))
            {
                EditorGUILayout.LabelField("位置・回転", EditorStyles.boldLabel);
                DrawLocalTransformFields(
                    EasyCarrySystemEditorSharedUtility.FindChildRecursive(targets.EasyCarrySystemRoot, attachPointName));
                return;
            }

            var position = targets.GetAttachPointPositionOffset(attachPointName);
            var rotation = targets.GetAttachPointRotationOffset(attachPointName);
            using (new EditorGUI.IndentLevelScope())
            {
                EditorGUI.BeginChangeCheck();
                position = EditorGUILayout.Vector3Field("位置オフセット", position);
                rotation = EditorGUILayout.Vector3Field("回転オフセット", rotation);
                if (!EditorGUI.EndChangeCheck())
                {
                    return;
                }

                Undo.RecordObject(targets, $"Edit {attachPointName} Offset");
                targets.SetAttachPointOffsets(attachPointName, position, rotation);
                ApplyConstraintOffset(targets, attachPointName, position, rotation);
                EditorUtility.SetDirty(targets);
            }
        }

        private static void ToggleItemCollisionEdit(EasyCarrySystemItemReference targets)
        {
            var next = !targets.CIItemSizeContactEditing;
            suppressSelectionChange = true;
            try
            {
                Undo.RecordObject(targets, "Toggle Item Collision Edit");
                EndAllEditModes(targets, false);
                targets.SetCIItemSizeContactEditing(next);
                targets.SetCIItemSizeEditing(next);
                EditorUtility.SetDirty(targets);

                if (next && targets.CIItemSize != null)
                {
                    EasyCarrySystemEditorSharedUtility.SetCIEditRootOriginConstraintEnabled(targets, false);
                    EasyCarrySystemEditorSharedUtility.SetMainConstraintSourceWeights(targets.EasyCarrySystemRoot, null);
                    LockInspector();
                    Selection.activeTransform = targets.CIItemSize;
                }
                else
                {
                    EasyCarrySystemEditorSharedUtility.SetCIEditRootOriginConstraintEnabled(targets, true);
                    // Return to the inspected object before unlocking to avoid an intermediate Inspector rebuild.
                    Selection.activeObject = targets.gameObject;
                    UnlockInspectorIfIdle(targets);
                    EasyCarrySystemEditorSharedUtility.CollapseEasyCarrySystemHierarchy(targets);
                }
            }
            finally
            {
                suppressSelectionChange = false;
            }
        }

        private static void ToggleAttachPointEdit(EasyCarrySystemItemReference targets, string attachPointName)
        {
            var next = !targets.GetAttachPointEditing(attachPointName);
            suppressSelectionChange = true;
            try
            {
                Undo.RecordObject(targets, $"Toggle {attachPointName} Edit");
                EndAllEditModes(targets, false);
                targets.SetAttachPointEditing(attachPointName, next);
                EditorUtility.SetDirty(targets);

                if (!next)
                {
                    DeleteEditObjects(targets, attachPointName);
                    // Return to the inspected object before unlocking to avoid an intermediate Inspector rebuild.
                    Selection.activeObject = targets.gameObject;
                    UnlockInspectorIfIdle(targets);
                    EasyCarrySystemEditorSharedUtility.CollapseEasyCarrySystemHierarchy(targets);
                    return;
                }

                EasyCarrySystemEditorSharedUtility.SetMainConstraintSourceWeights(targets.EasyCarrySystemRoot, attachPointName);
                if (EasyCarrySystemEditorSharedUtility.UsesBoneProxy(targets, attachPointName))
                {
                    var attachPoint = EasyCarrySystemEditorSharedUtility.FindChildRecursive(targets.EasyCarrySystemRoot, attachPointName);
                    if (attachPoint == null)
                    {
                        targets.SetAttachPointEditing(attachPointName, false);
                        return;
                    }

                    InitializeBoneProxyTransform(attachPoint, attachPointName);
                    EasyCarrySystemEditorSharedUtility.SetCIEditRootOriginConstraintEnabled(targets, false);
                    LockInspector();
                    Selection.activeTransform = attachPoint;
                }
                else
                {
                    EasyCarrySystemEditorSharedUtility.SetCIEditRootOriginConstraintEnabled(targets, false);
                    CreateEditObjects(targets, attachPointName);
                }
            }
            finally
            {
                suppressSelectionChange = false;
            }
        }

        private static void EndAllEditModes(EasyCarrySystemItemReference targets, bool unlockInspector)
        {
            EasyCarrySystemSlotEditorUtility.CaptureAndStoreSettings(targets);
            foreach (var attachPointName in EasyCarrySystemEditorSharedUtility.AttachPointNames)
            {
                targets.SetAttachPointEditing(attachPointName, false);
                DeleteEditObjects(targets, attachPointName);
            }

            targets.SetCIItemSizeEditing(false);
            targets.SetCIItemSizeContactEditing(false);
            targets.SetCIInputContactEditing(false);
            targets.SetCIOutputContactEditing(false);
            EasyCarrySystemEditorSharedUtility.SetItemOutputContactVisibility(targets, false);
            foreach (var contactName in EasyCarrySystemEditorSharedUtility.ContactNames)
            {
                targets.SetContactEditing(contactName, false);
            }

            EasyCarrySystemEditorSharedUtility.SetCIEditRootOriginConstraintEnabled(targets, true);
            EditorUtility.SetDirty(targets);
            if (unlockInspector)
            {
                UnlockInspector();
            }
        }

        private static void CreateEditObjects(EasyCarrySystemItemReference targets, string attachPointName)
        {
            var attachPoint = EasyCarrySystemEditorSharedUtility.FindChildRecursive(targets.EasyCarrySystemRoot, attachPointName);
            if (attachPoint == null)
            {
                return;
            }

            var constraint = EasyCarrySystemEditorSharedUtility.FindVrcParentConstraint(attachPoint);
            var source = EasyCarrySystemEditorSharedUtility.GetAttachPointReference(targets, attachPointName);
            if (constraint != null)
            {
                var serializedConstraint = new SerializedObject(constraint);
                var sourceProperty = serializedConstraint.FindProperty(EasyCarrySystemEditorSharedUtility.SourceTransformPath);
                source ??= sourceProperty?.objectReferenceValue as Transform;
                var positionProperty = serializedConstraint.FindProperty(EasyCarrySystemEditorSharedUtility.SourcePositionOffsetPath);
                var rotationProperty = serializedConstraint.FindProperty(EasyCarrySystemEditorSharedUtility.SourceRotationOffsetPath);
                if (positionProperty != null && rotationProperty != null)
                {
                    targets.SetAttachPointOffsets(attachPointName, positionProperty.vector3Value, rotationProperty.vector3Value);
                }
            }

            DeleteEditObjects(targets, attachPointName);
            var rootObject = new GameObject($"__EasyCarrySystem_{attachPointName}_EditRoot");
            var handleObject = new GameObject($"__EasyCarrySystem_{attachPointName}_EditHandle");
            Undo.RegisterCreatedObjectUndo(rootObject, $"Create {attachPointName} Edit Root");
            Undo.RegisterCreatedObjectUndo(handleObject, $"Create {attachPointName} Edit Handle");

            var editRoot = rootObject.transform;
            var editHandle = handleObject.transform;
            Undo.SetTransformParent(editRoot, targets.EasyCarrySystemRoot, $"Parent {attachPointName} Edit Root");
            editRoot.position = source != null ? source.position : attachPoint.position;
            editRoot.rotation = source != null ? source.rotation : attachPoint.rotation;
            editRoot.localScale = Vector3.one;
            Undo.SetTransformParent(editHandle, editRoot, $"Parent {attachPointName} Edit Handle");
            editHandle.localPosition = targets.GetAttachPointPositionOffset(attachPointName);
            editHandle.localRotation = Quaternion.Euler(targets.GetAttachPointRotationOffset(attachPointName));
            editHandle.localScale = Vector3.one;

            Undo.RecordObject(targets, $"Register {attachPointName} Edit Objects");
            targets.SetAttachPointEditObjects(attachPointName, editRoot, editHandle);
            EditorUtility.SetDirty(targets);
            LockInspector();
            Selection.activeTransform = editHandle;
        }

        private static void DeleteEditObjects(EasyCarrySystemItemReference targets, string attachPointName)
        {
            var editRoot = targets.GetAttachPointEditRoot(attachPointName)
                ?? EasyCarrySystemEditorSharedUtility.FindDirectChild(targets.EasyCarrySystemRoot,
                    $"__EasyCarrySystem_{attachPointName}_EditRoot");
            if (editRoot != null)
            {
                Undo.DestroyObjectImmediate(editRoot.gameObject);
            }

            targets.SetAttachPointEditObjects(attachPointName, null, null);
        }

        private static void SyncEditHandles()
        {
            if (Application.isPlaying)
            {
                return;
            }

            foreach (var targets in Resources.FindObjectsOfTypeAll<EasyCarrySystemItemReference>())
            {
                if (targets == null || EditorUtility.IsPersistent(targets))
                {
                    continue;
                }

                EasyCarrySystemEditorSharedUtility.SetCIEditRootOriginConstraintEnabled(
                    targets,
                    !IsAnyEditActive(targets));
                EasyCarrySystemEditorSharedUtility.SyncItemContactGroupTransforms(targets);

                foreach (var attachPointName in EasyCarrySystemEditorSharedUtility.AttachPointNames)
                {
                    var handle = targets.GetAttachPointEditHandle(attachPointName);
                    if (!targets.GetAttachPointEditing(attachPointName) || handle == null)
                    {
                        continue;
                    }

                    var position = handle.localPosition;
                    var rotation = EasyCarrySystemEditorSharedUtility.NormalizeEulerAngles(handle.localEulerAngles);
                    if (EasyCarrySystemEditorSharedUtility.Approximately(
                            targets.GetAttachPointPositionOffset(attachPointName), position)
                        && EasyCarrySystemEditorSharedUtility.Approximately(
                            targets.GetAttachPointRotationOffset(attachPointName), rotation))
                    {
                        continue;
                    }

                    Undo.RecordObject(targets, $"Update {attachPointName} Offset");
                    targets.SetAttachPointOffsets(attachPointName, position, rotation);
                    ApplyConstraintOffset(targets, attachPointName, position, rotation);
                    EditorUtility.SetDirty(targets);
                }
            }
        }

        private static void ApplyConstraintOffset(EasyCarrySystemItemReference targets, string attachPointName,
            Vector3 position, Vector3 rotation)
        {
            var attachPoint = EasyCarrySystemEditorSharedUtility.FindChildRecursive(targets.EasyCarrySystemRoot, attachPointName);
            var constraint = EasyCarrySystemEditorSharedUtility.FindVrcParentConstraint(attachPoint);
            if (constraint == null)
            {
                return;
            }

            var serializedConstraint = new SerializedObject(constraint);
            var positionProperty = serializedConstraint.FindProperty(EasyCarrySystemEditorSharedUtility.SourcePositionOffsetPath);
            var rotationProperty = serializedConstraint.FindProperty(EasyCarrySystemEditorSharedUtility.SourceRotationOffsetPath);
            if (positionProperty == null || rotationProperty == null)
            {
                return;
            }

            Undo.RecordObject(constraint, $"Set {attachPointName} Offset");
            positionProperty.vector3Value = position;
            rotationProperty.vector3Value = rotation;
            serializedConstraint.ApplyModifiedProperties();
            PrefabUtility.RecordPrefabInstancePropertyModifications(constraint);
            EditorUtility.SetDirty(constraint);
        }

        private static void InitializeBoneProxyTransform(Transform attachPoint, string attachPointName)
        {
            if (attachPoint.localPosition.sqrMagnitude > 0.00000001f
                || Quaternion.Angle(attachPoint.localRotation, Quaternion.identity) > 0.1f)
            {
                return;
            }

            var proxy = attachPoint.GetComponent<ModularAvatarBoneProxy>();
            if (proxy == null || proxy.boneReference == HumanBodyBones.LastBone)
            {
                return;
            }

            Transform reference = null;
            for (var current = attachPoint; current != null; current = current.parent)
            {
                var animator = current.GetComponent<Animator>();
                if (animator == null || !animator.isHuman)
                {
                    continue;
                }

                reference = animator.GetBoneTransform(proxy.boneReference);
                if (reference != null && !string.IsNullOrEmpty(proxy.subPath))
                {
                    reference = reference.Find(proxy.subPath);
                }
                break;
            }

            if (reference == null)
            {
                Debug.LogWarning($"MA Bone Proxy target was not found: {attachPointName}", attachPoint);
                return;
            }

            Undo.RecordObject(attachPoint, $"Initialize {attachPointName} Transform");
            attachPoint.position = reference.position;
            attachPoint.rotation = reference.rotation;
            PrefabUtility.RecordPrefabInstancePropertyModifications(attachPoint);
            EditorUtility.SetDirty(attachPoint);
        }

        private static void MirrorHandPosition(EasyCarrySystemItemReference targets, string sourceName)
        {
            var destinationName = sourceName == "AP_Hand_L" ? "AP_Hand_R" : "AP_Hand_L";
            var source = EasyCarrySystemEditorSharedUtility.FindChildRecursive(targets.EasyCarrySystemRoot, sourceName);
            var destination = EasyCarrySystemEditorSharedUtility.FindChildRecursive(targets.EasyCarrySystemRoot, destinationName);
            var avatarRoot = FindAvatarRoot(targets.EasyCarrySystemRoot);
            if (source == null || destination == null || avatarRoot == null)
            {
                Debug.LogError("反転コピーに必要な手持ち位置またはアバターRootが見つかりません。", targets);
                return;
            }

            var localPosition = avatarRoot.InverseTransformPoint(source.position);
            localPosition.x = -localPosition.x;
            var localRotation = Quaternion.Inverse(avatarRoot.rotation) * source.rotation;
            var mirroredRotation = new Quaternion(
                localRotation.x, -localRotation.y, -localRotation.z, localRotation.w).normalized;

            Undo.RecordObject(destination, "Mirror Copy Hand Position");
            destination.position = avatarRoot.TransformPoint(localPosition);
            destination.rotation = avatarRoot.rotation * mirroredRotation;
            PrefabUtility.RecordPrefabInstancePropertyModifications(destination);
            EditorUtility.SetDirty(destination);
            SceneView.RepaintAll();
        }

        private static Transform FindAvatarRoot(Transform source)
        {
            for (var current = source; current != null; current = current.parent)
            {
                var animator = current.GetComponent<Animator>();
                if (animator != null && animator.isHuman)
                {
                    return current;
                }
            }

            return source != null ? source.root : null;
        }

        private static void EndEditWhenSelectionLeaves()
        {
            if (suppressSelectionChange || Application.isPlaying)
            {
                return;
            }

            foreach (var targets in Resources.FindObjectsOfTypeAll<EasyCarrySystemItemReference>())
            {
                if (targets == null || EditorUtility.IsPersistent(targets) || !IsAnyEditActive(targets)
                    || IsSelectionWithinEdit(targets))
                {
                    continue;
                }

                Undo.RecordObject(targets, "Turn Off Easy Carry System Edit");
                EndAllEditModes(targets, true);
                EasyCarrySystemEditorSharedUtility.CollapseEasyCarrySystemHierarchy(targets);
            }
        }

        private static bool IsContactSelection(EasyCarrySystemItemReference targets, Transform selected)
        {
            if ((targets.CIItemSizeEditing || targets.CIItemSizeContactEditing) && selected == targets.CIItemSize)
            {
                return true;
            }

            if ((targets.CIInputContactEditing
                    && EasyCarrySystemEditorSharedUtility.IsItemContactGroupSelection(targets, true, selected))
                || (targets.CIOutputContactEditing
                    && EasyCarrySystemEditorSharedUtility.IsItemContactGroupSelection(targets, false, selected)))
            {
                return true;
            }

            if (!targets.AnyContactEditing()) return false;
            foreach (var contactName in EasyCarrySystemEditorSharedUtility.ContactNames)
            {
                if (targets.GetContactEditing(contactName)
                    && selected == targets.GetContactTransform(contactName))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsSelectionWithinEdit(EasyCarrySystemItemReference targets)
        {
            var selected = Selection.activeTransform;
            if (selected == null) return false;
            if (selected == targets.transform || selected == targets.EasyCarrySystemRoot
                || IsContactSelection(targets, selected)) return true;

            foreach (var attachPointName in EasyCarrySystemEditorSharedUtility.AttachPointNames)
            {
                if (!targets.GetAttachPointEditing(attachPointName))
                {
                    continue;
                }

                var attachPoint = EasyCarrySystemEditorSharedUtility.FindChildRecursive(targets.EasyCarrySystemRoot, attachPointName);
                if (EasyCarrySystemEditorSharedUtility.UsesBoneProxy(targets, attachPointName) && selected == attachPoint)
                {
                    return true;
                }

                var root = targets.GetAttachPointEditRoot(attachPointName);
                if (root != null && (selected == root || selected.IsChildOf(root)))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsAnyEditActive(EasyCarrySystemItemReference targets)
        {
            return targets.AnyAttachPointEditing() || targets.CIItemSizeEditing
                || targets.CIItemSizeContactEditing || targets.CIInputContactEditing
                || targets.CIOutputContactEditing || targets.AnyContactEditing();
        }

        private static void LockInspector()
        {
            EasyCarrySystemEditorSharedUtility.LockInspector();
        }

        private static void UnlockInspectorIfIdle(EasyCarrySystemItemReference targets)
        {
            if (!IsAnyEditActive(targets))
            {
                UnlockInspector();
            }
        }

        private static void UnlockInspector()
        {
            EasyCarrySystemEditorSharedUtility.UnlockInspector();
        }
    }
}
