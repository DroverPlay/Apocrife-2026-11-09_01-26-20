using UnityEngine;

namespace Apocrife.Core
{
    /// <summary>
    /// Поиск персонажа в сцене.
    ///
    /// PlayerInventory - служебный объект, он не совпадает с позицией игрока,
    /// поэтому расстояния до интерактивных объектов считаем от самого персонажа.
    /// </summary>
    public static class PlayerLookup
    {
        private static Transform _cached;

        /// <summary>Позиция персонажа (контроллер, а не служебный объект инвентаря).</summary>
        public static Transform Find()
        {
            // В онлайне в сцене есть несколько персонажей (свой и чужие).
            // Наводиться и взаимодействовать нужно всегда от СВОЕГО персонажа,
            // иначе второй игрок может взаимодействовать только рядом с хостом.
            if (OnlineSession.IsOnline)
            {
                NetworkedPlayer local = OnlineSession.LocalPlayer;
                if (local != null) return local.transform;
            }

            if (_cached != null && _cached.gameObject.activeInHierarchy) return _cached;

            Transform found = FindInternal();
            if (found != null) _cached = found;

            return found;
        }

        /// <summary>Забыть найденного персонажа (например, после смены сцены).</summary>
        public static void Reset()
        {
            _cached = null;
        }

        private static Transform FindInternal()
        {
            Muryotaisu.MuryotaisuController controller = Object.FindObjectOfType<Muryotaisu.MuryotaisuController>();
            if (controller != null) return controller.transform;

            Muryotaisu.CameraController camCtrl = Object.FindObjectOfType<Muryotaisu.CameraController>();
            if (camCtrl != null && camCtrl.player != null) return camCtrl.player;

            PlayerController pc = Object.FindObjectOfType<PlayerController>();
            if (pc != null) return pc.transform;

            CharacterController cc = Object.FindObjectOfType<CharacterController>();
            if (cc != null) return cc.transform;

            return null;
        }
    }
}
