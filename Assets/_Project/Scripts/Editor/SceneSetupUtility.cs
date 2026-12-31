using TheWarOfLogistic.Presentation.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TheWarOfLogistic.Editor
{
    public static class SceneSetupUtility
    {
        [MenuItem("The War of Logistic/Setup Playable Test Scene")]
        public static void SetupCurrentScene()
        {
            GameBootstrap existing = Object.FindAnyObjectByType<GameBootstrap>();
            if (existing == null)
            {
                GameObject go = new GameObject("GameBootstrap");
                go.AddComponent<GameBootstrap>();
                Undo.RegisterCreatedObjectUndo(go, "Create GameBootstrap");
                EditorSceneManager.MarkSceneDirty(go.scene);
                Debug.Log("[The War of Logistic] GameBootstrap pridan do sceny. Klikni na Play!");
            }
            else
            {
                Selection.activeGameObject = existing.gameObject;
                Debug.Log("[The War of Logistic] GameBootstrap uz ve scene existuje.");
            }
        }
    }
}
