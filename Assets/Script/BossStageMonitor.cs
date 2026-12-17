using UnityEngine;

/// <summary>Changes only the face displayed on the research facility monitor.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer))]
public sealed class BossStageMonitor : MonoBehaviour
{
    public enum Expression { Normal, Glare, Angry, Smug, Glitch, Offline }

    [SerializeField] private Sprite[] faces;
    private SpriteRenderer screen;

    private void Awake()
    {
        screen = GetComponent<SpriteRenderer>();
        Show(Expression.Normal);
    }

    public void Show(Expression expression)
    {
        int index = (int)expression;
        if (faces == null || index < 0 || index >= faces.Length || !faces[index]) return;
        if (!screen) screen = GetComponent<SpriteRenderer>();
        screen.sprite = faces[index];
    }
}
