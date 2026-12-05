using System.Collections.Generic;
using UnityEngine;

namespace Apocrife.Interaction
{
    /// <summary>
    /// Объект, с которым можно взаимодействовать, когда он попал под прицел.
    ///
    /// Регистрируется в общем списке - системе взаимодействия не нужно
    /// перебирать всю сцену каждый кадр.
    ///
    /// Наследники переопределяют Interact() и при необходимости Prompt.
    /// </summary>
    public class InteractionTarget : MonoBehaviour
    {
        /// <summary>Значение actionLabel по умолчанию - значит, подпись ещё не задана.</summary>
        public const string DefaultActionLabel = "взаимодействовать";

        private static readonly List<InteractionTarget> Targets = new List<InteractionTarget>();

        /// <summary>Все активные цели в сцене.</summary>
        public static IList<InteractionTarget> All => Targets;

        [Header("Подсказка")]
        [Tooltip("Что сделать с объектом: 'сесть в авто', 'подобрать Металлопрокат'")]
        public string actionLabel = DefaultActionLabel;

        [Tooltip("Клавиша действия. None - только подсказка, без действия по клавише")]
        public KeyCode interactKey = KeyCode.E;

        [Header("Область наведения")]
        [Tooltip("Максимальная дальность до объекта, метры")]
        public float maxDistance = 4f;

        [Tooltip("Цель доступна всегда, даже если не попала под прицел (например, выход из машины)")]
        public bool alwaysAvailable;

        [Tooltip("Смещение точки наведения относительно центра объекта")]
        public Vector3 focusOffset = Vector3.zero;

        /// <summary>Цель активна: объект включён и находится в сцене.</summary>
        public virtual bool IsAvailable => isActiveAndEnabled && gameObject.activeInHierarchy;

        /// <summary>Цель доступна всегда (игрок в машине - можно выйти).</summary>
        public virtual bool AlwaysAvailable => alwaysAvailable;

        /// <summary>Точка, на которую целится прицел.</summary>
        public virtual Vector3 FocusPoint => transform.position + focusOffset;

        /// <summary>Текст подсказки, который показывается под прицелом.</summary>
        public virtual string Prompt
        {
            get
            {
                if (interactKey == KeyCode.None) return actionLabel;
                return "Нажмите " + interactKey.ToString() + " чтобы " + actionLabel;
            }
        }

        protected virtual void OnEnable()
        {
            if (!Targets.Contains(this)) Targets.Add(this);
        }

        protected virtual void OnDisable()
        {
            Targets.Remove(this);
        }

        /// <summary>Выполнить действие. true - действие выполнено.</summary>
        public virtual bool Interact()
        {
            return false;
        }

        /// <summary>Цель под прицелом - можно подсветить её.</summary>
        public virtual void SetHighlighted(bool highlighted)
        {
        }
    }
}
