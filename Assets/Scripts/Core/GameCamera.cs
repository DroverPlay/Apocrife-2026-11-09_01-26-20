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
            // В онлайне у каждого игрока своя камера — взаимодействовать и
            // прицеливаться нужно только камерой СВОЕГО персонажа.
            if (OnlineSession.IsOnline)
            {
                NetworkedPlayer local = OnlineSession.LocalPlayer;
                if (local != null)
                {
                    Muryotaisu.CameraController localCtrl = local.GetComponentInChildren<Muryotaisu.CameraController>(true);
                    if (localCtrl != null)
                    {
                        Camera localCam = localCtrl.GetComponent<Camera>();
                        if (localCam != null && localCam.enabled)
                        {
                            _cached = localCam;
                            return localCam;
                        }
                    }

                    Camera childCam = local.GetComponentInChildren<Camera>(true);
                    if (childCam != null && childCam.enabled)
                    {
                        _cached = childCam;
                        return childCam;
                    }
                }
            }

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