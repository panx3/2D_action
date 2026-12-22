using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ClockTowerMantisPresentation))]
public sealed class MantisSteelPositionEditor : Editor
{
    private void OnSceneGUI()
    {
        if (Application.isPlaying) return;
        serializedObject.Update();
        Point("nearLeft", "手前 左", new Color(1f, 0.74f, 0.21f), 1.675f);
        Point("nearRight", "手前 右", new Color(1f, 0.74f, 0.21f), 1.675f);
        Point("rearLeft", "奥 左", Color.cyan, 1.025f);
        Point("rearRight", "奥 右", Color.cyan, 1.025f);
        serializedObject.ApplyModifiedProperties();
    }

    private void Point(string field, string label, Color color, float halfWidth)
    {
        var prop = serializedObject.FindProperty(field);
        var origin = ((ClockTowerMantisPresentation)target).transform.position;
        Vector3 position = origin + (Vector3)prop.vector2Value;
        using (new Handles.DrawingScope(color))
        {
            Vector3 edge = new Vector3(halfWidth, prop.vector2Value.x < 0 ? halfWidth / 2 : -halfWidth / 2);
            Handles.DrawAAPolyLine(3f, position - edge, position + edge);
            Handles.Label(position + Vector3.up * 0.42f, label);
            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.FreeMoveHandle(position, HandleUtility.GetHandleSize(position) * 0.1f,
                Vector3.one * 0.1f, Handles.DotHandleCap);
            if (EditorGUI.EndChangeCheck()) prop.vector2Value = moved - origin;
        }
    }
}
