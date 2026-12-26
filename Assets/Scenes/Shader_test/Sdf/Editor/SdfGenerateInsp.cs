using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(SdfGenerate))]
public class SdfGenerateInsp : Editor
{
    public override void OnInspectorGUI()
    {
        base.DrawDefaultInspector();

        var sdfGenerate = target as SdfGenerate;

        EditorGUILayout.Space(10);
        EditorGUILayout.HelpBox("第1步：将指定目录下的贴图批量转换为 SDF", MessageType.Info);
        if (GUILayout.Button("批量生成 SDF (Batch Generate)", GUILayout.Height(30)))
        {
            BatchGen(sdfGenerate);
        }

        EditorGUILayout.Space(20);
        EditorGUILayout.HelpBox("第2步：将 savePath 中的 8 张 SDF 贴图合并为 1 张", MessageType.Info);
        if (GUILayout.Button("合并 8 张 SDF (Blend SDF)", GUILayout.Height(30)))
        {
            BlendSDFs(sdfGenerate);
        }
    }

    private static void BatchGen(SdfGenerate sdfGenerate)
    {
        if (sdfGenerate.shader == null)
        {
            Debug.LogError("Shader is null! 请先赋予 SDF 生成 Shader。");
            return;
        }

        if (string.IsNullOrEmpty(sdfGenerate.inputPath) || !AssetDatabase.IsValidFolder(sdfGenerate.inputPath))
        {
            Debug.LogError($"输入路径无效或不存在: {sdfGenerate.inputPath}");
            return;
        }

        if (string.IsNullOrEmpty(sdfGenerate.savePath))
        {
            Debug.LogError("savePath is empty! 请填写保存路径。");
            return;
        }

        if (!Directory.Exists(sdfGenerate.savePath)) Directory.CreateDirectory(sdfGenerate.savePath);

        string[] guids = AssetDatabase.FindAssets("t:Texture", new string[] { sdfGenerate.inputPath });

        if (guids.Length == 0)
        {
            Debug.LogWarning($"在路径 {sdfGenerate.inputPath} 下没有找到任何贴图资源。");
            return;
        }

        System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        watch.Start();

        try
        {
            for (int i = 0; i < guids.Length; i++)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                Texture sourceTexture = AssetDatabase.LoadAssetAtPath<Texture>(assetPath);

                if (sourceTexture != null)
                {
                    EditorUtility.DisplayProgressBar("批量生成 SDF", $"正在处理: {sourceTexture.name} ({i + 1}/{guids.Length})", (float)i / guids.Length);
                    ProcessSingleTexture(sdfGenerate, sourceTexture);
                }
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        watch.Stop();
        Debug.Log($"<color=green>批量生成完成！共处理 {guids.Length} 张贴图。总耗时：{watch.ElapsedMilliseconds / 1000.0} 秒。</color>");
        AssetDatabase.Refresh();
    }

    private static void ProcessSingleTexture(SdfGenerate sdfGenerate, Texture sourceTexture)
    {
        sdfGenerate.rt = new RenderTexture((int)sdfGenerate.size.x, (int)sdfGenerate.size.y, 32, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);

        Material mat = new Material(sdfGenerate.shader);
        mat.hideFlags = HideFlags.DontSave;
        mat.SetFloat("_range", sdfGenerate.spread);

        RenderTextureDescriptor desc = new RenderTextureDescriptor(sdfGenerate.rt.width, sdfGenerate.rt.height, sdfGenerate.rt.format, 32);
        desc.sRGB = false;
        var input_rt = RenderTexture.GetTemporary(desc);

        Graphics.Blit(sourceTexture, input_rt);
        Graphics.Blit(input_rt, sdfGenerate.rt, mat);
        RenderTexture.ReleaseTemporary(input_rt);

        Texture2D tex = new Texture2D(sdfGenerate.rt.width, sdfGenerate.rt.height, TextureFormat.RGB24, false, true);

        RenderTexture.active = sdfGenerate.rt;
        tex.ReadPixels(new Rect(0, 0, sdfGenerate.rt.width, sdfGenerate.rt.height), 0, 0);
        tex.Apply();
        RenderTexture.active = null;

        string newFileName = sourceTexture.name + sdfGenerate.fileSuffix + ".png";
        string fullSavePath = Path.Combine(sdfGenerate.savePath, newFileName).Replace("\\", "/");

        File.WriteAllBytes(fullSavePath, tex.EncodeToPNG());

        Object.DestroyImmediate(mat);
        Object.DestroyImmediate(tex);
        sdfGenerate.rt.Release();
        sdfGenerate.rt = null;

        string assetRelativePath = fullSavePath;
        if (assetRelativePath.StartsWith(Application.dataPath))
        {
            assetRelativePath = "Assets" + assetRelativePath.Substring(Application.dataPath.Length);
        }

        AssetDatabase.ImportAsset(assetRelativePath, ImportAssetOptions.ForceUpdate);
        TextureImporter importer = AssetImporter.GetAtPath(assetRelativePath) as TextureImporter;
        if (importer != null)
        {
            importer.sRGBTexture = false;
            importer.SaveAndReimport();
        }
    }

    private static void BlendSDFs(SdfGenerate sdfGenerate)
    {
        if (sdfGenerate.blendShader == null)
        {
            Debug.LogError("Blend Shader为空！请将上方提供的 sdf/blend shader 拖入该槽位。");
            return;
        }

        if (string.IsNullOrEmpty(sdfGenerate.savePath) || !AssetDatabase.IsValidFolder(sdfGenerate.savePath))
        {
            Debug.LogError($"作为输入的 SDF 文件夹路径无效: {sdfGenerate.savePath}");
            return;
        }

        string[] guids = AssetDatabase.FindAssets("t:Texture", new string[] { sdfGenerate.savePath });
        if (guids.Length != 8)
        {
            Debug.LogError($"合并失败！要求 {sdfGenerate.savePath} 目录下必须且只能有 8 张贴图，当前找到了 {guids.Length} 张。请清理文件夹后重试。");
            return;
        }

        List<string> paths = new List<string>();
        foreach (var g in guids)
        {
            paths.Add(AssetDatabase.GUIDToAssetPath(g));
        }
        paths.Sort();

        Texture[] textures = new Texture[8];
        for (int i = 0; i < 8; i++)
        {
            textures[i] = AssetDatabase.LoadAssetAtPath<Texture>(paths[i]);
            if (textures[i] == null)
            {
                Debug.LogError($"无法加载贴图: {paths[i]}");
                return;
            }
        }

        Material blendMat = new Material(sdfGenerate.blendShader);
        blendMat.hideFlags = HideFlags.DontSave;

        for (int i = 0; i < 8; i++)
        {
            blendMat.SetTexture($"_MainTex{i + 1}", textures[i]);
        }

        blendMat.SetFloat("_delta", sdfGenerate.blendDelta);

        int width = textures[0].width;
        int height = textures[0].height;

        RenderTexture blendRt = new RenderTexture(width, height, 0, RenderTextureFormat.R8, RenderTextureReadWrite.Linear);

        Graphics.Blit(textures[0], blendRt, blendMat);

        Texture2D resultTex = new Texture2D(width, height, TextureFormat.R8, false, true);
        RenderTexture.active = blendRt;
        resultTex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        resultTex.Apply();
        RenderTexture.active = null;

        if (string.IsNullOrEmpty(sdfGenerate.blendSavePath))
        {
            Debug.LogError("合并贴图保存路径 (blendSavePath) 为空！");
            return;
        }
        if (!Directory.Exists(sdfGenerate.blendSavePath))
        {
            Directory.CreateDirectory(sdfGenerate.blendSavePath);
        }

        string fullSavePath = Path.Combine(sdfGenerate.blendSavePath, sdfGenerate.blendFileName + ".png").Replace("\\", "/");
        File.WriteAllBytes(fullSavePath, resultTex.EncodeToPNG());

        Object.DestroyImmediate(blendMat);
        Object.DestroyImmediate(resultTex);
        blendRt.Release();

        AssetDatabase.Refresh();
        string assetRelativePath = fullSavePath;
        if (assetRelativePath.StartsWith(Application.dataPath))
        {
            assetRelativePath = "Assets" + assetRelativePath.Substring(Application.dataPath.Length);
        }

        AssetDatabase.ImportAsset(assetRelativePath, ImportAssetOptions.ForceUpdate);
        TextureImporter importer = AssetImporter.GetAtPath(assetRelativePath) as TextureImporter;
        if (importer != null)
        {
            importer.sRGBTexture = false;
            importer.SaveAndReimport();
        }

        Debug.Log($"<color=cyan>合并成功！共提取了 8 张 SDF，融合结果已保存至：{fullSavePath}</color>");
    }
}
