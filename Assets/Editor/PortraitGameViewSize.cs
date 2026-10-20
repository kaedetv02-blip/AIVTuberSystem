using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// 9:16 縦長配信用に、Game ビューへ「9:16 配信 (1080x1920)」の解像度を追加して選択する。
// Unity の内部 API をリフレクションで使うため、失敗したときは手動での設定方法をログに出す。
public static class PortraitGameViewSize
{
    private const string SizeLabel = "9:16 配信";
    private const int Width = 1080;
    private const int Height = 1920;

    [MenuItem("AIVTuber/画面/Gameビューを 9:16 (1080x1920) にする")]
    public static void Apply()
    {
        try
        {
            Assembly editorAssembly = typeof(Editor).Assembly;
            Type sizesType = editorAssembly.GetType("UnityEditor.GameViewSizes");
            Type singletonType = typeof(ScriptableSingleton<>).MakeGenericType(sizesType);
            object sizes = singletonType.GetProperty("instance").GetValue(null);
            object group = sizesType.GetMethod("GetGroup").Invoke(sizes, new object[] { (int)GameViewSizeGroupType.Standalone });
            Type groupType = group.GetType();

            int index = FindSize(group, groupType);
            if (index < 0)
            {
                Type sizeType = editorAssembly.GetType("UnityEditor.GameViewSize");
                Type sizeKindType = editorAssembly.GetType("UnityEditor.GameViewSizeType");
                object fixedResolution = Enum.Parse(sizeKindType, "FixedResolution");
                object newSize = Activator.CreateInstance(sizeType, fixedResolution, Width, Height, SizeLabel);
                groupType.GetMethod("AddCustomSize").Invoke(group, new[] { newSize });
                sizesType.GetMethod("SaveToHDD")?.Invoke(sizes, null);
                index = FindSize(group, groupType);
            }

            Type gameViewType = editorAssembly.GetType("UnityEditor.GameView");
            EditorWindow gameView = EditorWindow.GetWindow(gameViewType);
            PropertyInfo selected = gameViewType.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (selected != null && index >= 0) selected.SetValue(gameView, index);
            else gameViewType.GetMethod("SizeSelectionCallback", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(gameView, new object[] { index, null });
            gameView.Repaint();
            Debug.Log($"Game ビューを {SizeLabel} ({Width}x{Height}) にしました。");
        }
        catch (Exception exception)
        {
            Debug.LogWarning("Game ビューの解像度を自動で切り替えられませんでした。Game ビュー上部の解像度メニューの「+」から 1080x1920 を追加して選んでください。\n" + exception);
        }
    }

    private static int FindSize(object group, Type groupType)
    {
        int total = (int)groupType.GetMethod("GetTotalCount").Invoke(group, null);
        MethodInfo getSize = groupType.GetMethod("GetGameViewSize");
        for (int i = 0; i < total; i++)
        {
            object size = getSize.Invoke(group, new object[] { i });
            Type t = size.GetType();
            int w = (int)t.GetProperty("width").GetValue(size);
            int h = (int)t.GetProperty("height").GetValue(size);
            if (w == Width && h == Height) return i;
        }
        return -1;
    }
}
