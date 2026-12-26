using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace RampTools
{
    /// <summary>
    /// 访问 UnityEditor 内部 API（Gradient / Curve 编辑器）。
    /// 必须放在 Unity.InternalAPIEditorBridge.* 程序集内。
    /// </summary>
    public static class ReflectionHelper
    {
        #region GUI

        static readonly MethodInfo GuiButtonMethod = typeof(GUI).GetMethod("Button", BindingFlags.Static | BindingFlags.NonPublic);

        public static bool GUI_Button(Rect position, int id, GUIContent content, GUIStyle style)
        {
            return (bool)GuiButtonMethod.Invoke(null, new object[] { position, id, content, style });
        }

        #endregion

        #region GradientEditor

        static readonly FieldInfo MaxNumKeysField = typeof(GradientEditor).GetField("k_MaxNumKeys", BindingFlags.Static | BindingFlags.NonPublic);
        public static readonly int maxGradientKeyCount = (int)MaxNumKeysField.GetValue(null);

        static readonly FieldInfo SelectedSwatchField = typeof(GradientEditor).GetField("m_SelectedSwatch", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static GradientEditor.Swatch GetSelectedSwatch(this GradientEditor gradientEditor)
        {
            return SelectedSwatchField.GetValue(gradientEditor) as GradientEditor.Swatch;
        }

        internal static void SetSelectedSwatch(this GradientEditor gradientEditor, GradientEditor.Swatch swatch)
        {
            SelectedSwatchField.SetValue(gradientEditor, swatch);
        }

        static readonly FieldInfo RgbSwatchesField = typeof(GradientEditor).GetField("m_RGBSwatches", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static List<GradientEditor.Swatch> GetRGBdSwatches(this GradientEditor gradientEditor)
        {
            return RgbSwatchesField.GetValue(gradientEditor) as List<GradientEditor.Swatch>;
        }

        static readonly FieldInfo AlphaSwatchesField = typeof(GradientEditor).GetField("m_AlphaSwatches", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static List<GradientEditor.Swatch> GetAlphaSwatches(this GradientEditor gradientEditor)
        {
            return AlphaSwatchesField.GetValue(gradientEditor) as List<GradientEditor.Swatch>;
        }

        static object s_StylesValue;
        static readonly FieldInfo StylesField = typeof(GradientEditor).GetField("s_Styles", BindingFlags.Static | BindingFlags.NonPublic);

        public static void GradientEditor_SetStyles()
        {
            s_StylesValue ??= Activator.CreateInstance(typeof(GradientEditor).GetNestedType("Styles", BindingFlags.NonPublic));
            StylesField.SetValue(null, s_StylesValue);
        }

        static readonly MethodInfo ShowSwatchArrayMethod = typeof(GradientEditor)
            .GetMethod("ShowSwatchArray", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(Rect), typeof(List<GradientEditor.Swatch>), typeof(bool) }, null);

        internal static void ShowSwatchArray(this GradientEditor gradientEditor, Rect position, List<GradientEditor.Swatch> swatches, bool isAlpha)
        {
            ShowSwatchArrayMethod.Invoke(gradientEditor, new object[] { position, swatches, isAlpha });
        }

        static readonly MethodInfo GetTimeMethod = typeof(GradientEditor).GetMethod("GetTime", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static float GetTime(this GradientEditor gradientEditor, float actualTime)
        {
            return (float)GetTimeMethod.Invoke(gradientEditor, new object[] { actualTime });
        }

        #endregion

        #region CurveEditor

        static readonly FieldInfo CurveEditorField = typeof(CurveEditorWindow).GetField("m_CurveEditor", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static CurveEditor GetCurveEditor(this CurveEditorWindow curveEditorWindow)
        {
            return CurveEditorField.GetValue(curveEditorWindow) as CurveEditor;
        }

        static readonly MethodInfo AddKeyAtTimeMethod = typeof(CurveEditor).GetMethod("AddKeyAtTime", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static CurveSelection AddKeyAtTime(this CurveEditor curveEditor, CurveWrapper cw, float time)
        {
            return AddKeyAtTimeMethod.Invoke(curveEditor, new object[] { cw, time }) as CurveSelection;
        }

        #endregion
    }
}
