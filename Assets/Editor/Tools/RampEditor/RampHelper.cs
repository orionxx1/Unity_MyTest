using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RampTools
{
    public static class RampHelper
    {
        public static readonly string projectPath = Application.dataPath.Substring(0, Application.dataPath.Length - 6);

        public static bool HasGradient(AssetImporter assetImporter)
        {
            return assetImporter != null && assetImporter.userData.Contains("#");
        }

        public static LwguiGradient GetGradientFromTexture(Texture texture, out bool isDirty, bool doDiscard = false, bool doRegisterUndo = false)
        {
            isDirty = false;
            if (texture == null) return null;

            var assetImporter = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture));
            if (doRegisterUndo)
                LwguiGradientWindow.RegisterRampMapUndo(texture, assetImporter);

            if (assetImporter != null && HasGradient(assetImporter))
            {
                isDirty = DecodeGradientFromJSON(assetImporter.userData, out var savedGradient, out var editingGradient);
                return doDiscard ? savedGradient : editingGradient;
            }

            Debug.LogError("RampEditor: 找不到贴图曲线数据。移动或复制 Ramp 时请连同 .meta 一起带走。\n" + texture.name);
            return null;
        }

        public static void SetGradientToTexture(Texture texture, LwguiGradient gradient, bool doSaveToDisk = false)
        {
            if (texture == null || gradient == null) return;

            var texture2D = (Texture2D)texture;
            var path = AssetDatabase.GetAssetPath(texture);
            var assetImporter = AssetImporter.GetAtPath(path);

            LwguiGradientWindow.RegisterRampMapUndo(texture2D, assetImporter);

            var pixels = gradient.GetPixels(texture.width, texture.height);
            texture2D.SetPixels(pixels);
            texture2D.Apply();

            DecodeGradientFromJSON(assetImporter.userData, out var savedGradient, out _);
            assetImporter.userData = EncodeGradientToJSON(doSaveToDisk ? gradient : savedGradient, gradient);

            if (doSaveToDisk)
            {
                File.WriteAllBytes(projectPath + path, texture2D.EncodeToPNG());
                assetImporter.SaveAndReimport();
            }
        }

        static string EncodeGradientToJSON(LwguiGradient savedGradient, LwguiGradient editingGradient)
        {
            var savedJSON = savedGradient != null ? EditorJsonUtility.ToJson(savedGradient) : " ";
            var editingJSON = editingGradient != null ? EditorJsonUtility.ToJson(editingGradient) : " ";
            return savedJSON + "#" + editingJSON;
        }

        static bool DecodeGradientFromJSON(string json, out LwguiGradient savedGradient, out LwguiGradient editingGradient)
        {
            savedGradient = new LwguiGradient();
            editingGradient = new LwguiGradient();

            if (string.IsNullOrEmpty(json) || !json.Contains("#"))
                return false;

            var isLegacyJSON = json.Contains("MonoBehaviour");
            var subJSONs = json.Split('#');

            if (isLegacyJSON)
            {
                var savedLegacy = ScriptableObject.CreateInstance<LegacyGradientObject>();
                var editingLegacy = ScriptableObject.CreateInstance<LegacyGradientObject>();
                EditorJsonUtility.FromJsonOverwrite(subJSONs[0], savedLegacy);
                if (subJSONs.Length > 1)
                    EditorJsonUtility.FromJsonOverwrite(subJSONs[1], editingLegacy);
                savedGradient = LwguiGradient.FromGradient(savedLegacy.gradient);
                editingGradient = LwguiGradient.FromGradient(editingLegacy.gradient);
            }
            else
            {
                EditorJsonUtility.FromJsonOverwrite(subJSONs[0], savedGradient);
                if (subJSONs.Length > 1)
                    EditorJsonUtility.FromJsonOverwrite(subJSONs[1], editingGradient);
            }

            return subJSONs[0] != subJSONs[1];
        }

        public static bool CreateAndSaveNewGradientTexture(int width, int height, string unityPath, bool isLinear)
        {
            var gradient = new LwguiGradient();
            var ramp = gradient.GetPreviewRampTexture(width, height, ColorSpace.Linear);
            File.WriteAllBytes(projectPath + unityPath, ramp.EncodeToPNG());

            AssetDatabase.ImportAsset(unityPath);
            var textureImporter = AssetImporter.GetAtPath(unityPath) as TextureImporter;
            textureImporter.wrapMode = TextureWrapMode.Clamp;
            textureImporter.isReadable = true;
            textureImporter.textureCompression = TextureImporterCompression.Uncompressed;
            textureImporter.alphaSource = TextureImporterAlphaSource.FromInput;
            textureImporter.mipmapEnabled = false;
            textureImporter.sRGBTexture = !isLinear;

            var platformTextureSettings = textureImporter.GetDefaultPlatformTextureSettings();
            platformTextureSettings.format = TextureImporterFormat.RGBA32;
            platformTextureSettings.textureCompression = TextureImporterCompression.Uncompressed;
            textureImporter.SetPlatformTextureSettings(platformTextureSettings);

            textureImporter.userData = EncodeGradientToJSON(gradient, gradient);
            textureImporter.SaveAndReimport();
            return true;
        }

        public static void RampSelector(Rect rect, string rootPath, Action<Texture2D> switchRampMapEvent)
        {
            var e = Event.current;
            if (e.type != EventType.MouseDown || !rect.Contains(e.mousePosition))
                return;

            e.Use();
            if (!AssetDatabase.IsValidFolder(rootPath))
                return;

            var textureGUIDs = AssetDatabase.FindAssets("t:Texture2D", new[] { rootPath });
            var rampMaps = textureGUIDs.Select(guid =>
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var assetImporter = AssetImporter.GetAtPath(path);
                return HasGradient(assetImporter) ? AssetDatabase.LoadAssetAtPath<Texture2D>(path) : null;
            }).ToArray();
            RampSelectorWindow.ShowWindow(rampMaps, switchRampMapEvent);
        }
    }

    [Serializable]
    class LegacyGradientObject : ScriptableObject
    {
        public Gradient gradient = new Gradient();
    }

    class RampSelectorWindow : EditorWindow
    {
        Texture2D[] _rampMaps;
        Vector2 _scrollPosition;
        Action<Texture2D> _switchRampMapEvent;

        public static void ShowWindow(Texture2D[] rampMaps, Action<Texture2D> switchRampMapEvent)
        {
            var window = CreateInstance<RampSelectorWindow>();
            window.titleContent = new GUIContent("选择 Ramp");
            window.minSize = new Vector2(400, 500);
            window._rampMaps = rampMaps;
            window._switchRampMapEvent = switchRampMapEvent;
            window.ShowAuxWindow();
        }

        void OnGUI()
        {
            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);
            foreach (var rampMap in _rampMaps)
            {
                if (rampMap == null) continue;
                EditorGUILayout.BeginHorizontal();
                var guiContent = new GUIContent(rampMap.name);
                var rect = EditorGUILayout.GetControlRect();
                var buttonWidth = Mathf.Min(300f, Mathf.Max(GUI.skin.button.CalcSize(guiContent).x, rect.width * 0.35f));
                var buttonRect = new Rect(rect.x + rect.width - buttonWidth, rect.y, buttonWidth, rect.height);
                var previewRect = new Rect(rect.x, rect.y, rect.width - buttonWidth - 3.0f, rect.height);
                if (GUI.Button(buttonRect, guiContent) && _switchRampMapEvent != null)
                {
                    _switchRampMapEvent(rampMap);
                    Close();
                }
                EditorGUI.DrawPreviewTexture(previewRect, rampMap);
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();
        }
    }
}
