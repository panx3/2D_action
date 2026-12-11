using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Play Modeだけ、時計台の手前を確認用の開始地点にする。</summary>
[InitializeOnLoad]
public static class Stage2ClockTowerPreview
{
    private const string ScenePath = "Assets/Scenes/Stage2 Comp.unity";
    private const string MenuPath = "鉄球少女/Stage2/時計台の少し手前から試遊";
    private const string PendingKey = "IronBallGirl.Stage2.ClockTowerPreview";

    static Stage2ClockTowerPreview()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    [MenuItem(MenuPath, true)]
    private static bool CanPlay() => !EditorApplication.isPlayingOrWillChangePlaymode &&
        !EditorApplication.isCompiling && SceneManager.GetActiveScene().path == ScenePath;

    [MenuItem(MenuPath)]
    public static void PlayFromClock()
    {
        if (!CanPlay()) return;
        SessionState.SetBool(PendingKey, true);
        EditorApplication.EnterPlaymode();
    }

    private static void OnPlayModeChanged(PlayModeStateChange change)
    {
        if (!SessionState.GetBool(PendingKey, false)) return;
        if (change == PlayModeStateChange.EnteredPlayMode) EditorApplication.delayCall += PositionPreview;
        if (change == PlayModeStateChange.EnteredEditMode) SessionState.EraseBool(PendingKey);
    }

    private static void PositionPreview()
    {
        SessionState.EraseBool(PendingKey);
        if (!EditorApplication.isPlaying || SceneManager.GetActiveScene().path != ScenePath) return;
        Player player = Object.FindAnyObjectByType<Player>();
        GimmickRespawnController respawn = Object.FindAnyObjectByType<GimmickRespawnController>();
        if (player == null || respawn == null) return;

        Vector3 start = new Vector3(445.1f, 34.6f, player.transform.position.z);
        if (player.TryGetComponent(out PlayerStartIntro intro)) intro.enabled = false;
        player.SetLaunchFacing(1f);
        respawn.RespawnAt(start, true);
        DeathRespawnManager death = Object.FindAnyObjectByType<DeathRespawnManager>();
        if (death != null) death.RegisterCheckpoint(start);
        EditorApplication.ExecuteMenuItem("Window/General/Game");
    }
}
