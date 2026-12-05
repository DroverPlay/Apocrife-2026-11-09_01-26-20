using UnityEngine;

namespace Apocrife.Core
{
    /// <summary>
    /// Поиск игровой камеры.
    ///
    /// Camera.main работает только если камера помечена тегом MainCamera,
    /// а в сценах TestScene, Game и CreateCharacter камера без этого тега.
    /// Поэтому сначала берём Camera.main, а если его нет - ищем камеру
    /// контроллера камеры, и только потом любую активную камеру.
    /// </summary>
    public static class GameCamera
    {
        private static Camera _cached;

        /// <summary>Камера, которой сейчас смотрит игрок.</summary>
        public static Camera Find()
        {
            Camera main = Camera.main;
            if (main != null)
            {
                _cached = main;
                return main;
            }

            if (_cached != null && _cached.isActiveAndEnabled) return _cached;

            Muryotaisu.CameraController controller = Object.FindObjectOfType<Muryotaisu.CameraController>();
            if (controller != null)
            {
                Camera controllerCam = controller.GetComponent<Camera>();
                if (controllerCam != null)
                {
                    _cached = controllerCam;
                    return controllerCam;
                }
            }

            Camera cam = Object.FindObjectOfType<Camera>();
            if (cam != null) _cached = cam;

            return cam;
        }
    }
}