#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Apocrife.EditorTools
{
    /// <summary>
    /// Убирает верстак из сцены, где ему не место (например, из главного меню).
    /// Нужен потому, что автогенератор крафта ставит верстак в активную сцену,
    /// если в ней нет машины.
    /// Также служит триггером перезагрузки домена для маркеров .request.
    /// </summary>
    public static class SceneCleanup
    {
        public static int RemoveWorkbench(bool saveScene = true)
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) return 0;

            int removed = 0;
            GameObject[] roots = scene.GetRootGameObjects();

            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name != "WRX_Workbench") continue;

                Undo.DestroyObjectImmediate(roots[i]);
                removed++;
            }

            if (removed > 0 && saveScene)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log("[Cleanup] Удалено верстаков из сцены " + scene.name + ": " + removed);
            }

            return removed;
        }
    }
}
#endif
