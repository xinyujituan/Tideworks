using UnityEditor;
using UnityEditor.SceneManagement;

public static class TideCommunity
{
    // Called only by the player's explicit Play.cmd invocation.
    public static void OpenGame()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene("Assets/Scenes/Starport.unity");
            EditorApplication.EnterPlaymode();
        };
    }
}
