using UnityEngine;

namespace Apocrife.CarAssembly
{
    /// <summary>
    /// Связь между физикой колёс (WheelCollider) и визуальными узлами колеса.
    ///
    /// ЗАЧЕМ ЭТОТ КЛАСС
    /// -----------------
    /// WRXCarController каждый кадр двигает визуальный узел колеса (обод)
    /// в позу, которую вернул WheelCollider.GetWorldPose:
    ///
    ///     void ApplyWheel(WheelCollider wc, Transform mesh, ...)
    ///     {
    ///         wc.GetWorldPose(out pos, out rot);
    ///         mesh.SetPositionAndRotation(pos - meshRot * hubLocal, meshRot);
    ///     }
    ///
    /// Пока машина стоит на сборочном стенде, коллайдеры колёс выключены
    /// (машина статична). У ВЫКЛЮЧЕННОГО WheelCollider GetWorldPose возвращает
    /// позу (0,0,0) - начало координат. Из-за этого обод уезжал из арки,
    /// и игрок видел только шину с болтами.
    ///
    /// Поэтому на время сборки контроллеру нельзя двигать меши: ссылки
    /// на визуальные узлы хранятся здесь, а CarAssemblyManager возвращает
    /// их контроллеру в момент завершения сборки, когда коллайдеры колёс
    /// включаются и машина начинает ездить.
    ///
    /// Класс WRXCarController при этом не меняется.
    /// </summary>
    [DisallowMultipleComponent]
    public class CarWheelVisuals : MonoBehaviour
    {
        [Header("Передние колёса")]
        public WheelCollider[] frontWheels = new WheelCollider[0];
        public Transform[] frontMeshes = new Transform[0];

        [Header("Задние колёса")]
        public WheelCollider[] rearWheels = new WheelCollider[0];
        public Transform[] rearMeshes = new Transform[0];

        /// <summary>
        /// Вернуть контроллеру машины ссылки на визуальные узлы колёс.
        /// После этого WRXCarController снова двигает обод по позе
        /// WheelCollider - то есть колесо крутится при езде.
        ///
        /// Возвращает true, если ссылки были восстановлены.
        /// </summary>
        public bool BindToController(WRXCarController controller)
        {
            if (controller == null) return false;

            controller.frontWheels = frontWheels != null ? frontWheels : new WheelCollider[0];
            controller.rearWheels = rearWheels != null ? rearWheels : new WheelCollider[0];
            controller.frontMeshes = frontMeshes != null ? frontMeshes : new Transform[0];
            controller.rearMeshes = rearMeshes != null ? rearMeshes : new Transform[0];

            return controller.frontMeshes.Length > 0 || controller.rearMeshes.Length > 0;
        }

        /// <summary>Включить или выключить все коллайдеры колёс.</summary>
        public void SetWheelCollidersEnabled(bool value)
        {
            SetEnabled(frontWheels, value);
            SetEnabled(rearWheels, value);
        }

        private static void SetEnabled(WheelCollider[] wheels, bool value)
        {
            if (wheels == null) return;
            for (int i = 0; i < wheels.Length; i++)
            {
                if (wheels[i] == null) continue;
                wheels[i].enabled = value;
            }
        }
    }
}
