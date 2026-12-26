using UnityEngine;

[RequireComponent(typeof(Animator))]
public class PlayerAnimationController : MonoBehaviour
{
    private static readonly int VelocityXHash = Animator.StringToHash("VelocityX");
    private static readonly int VelocityYHash = Animator.StringToHash("VelocityY");
    private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
    private static readonly int JumpHash = Animator.StringToHash("Jump");

    private Animator animator;
    private PlayerController playerController;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        playerController = GetComponent<PlayerController>();
    }

    private void Update()
    {
        UpdateAnimator();
    }

    private void UpdateAnimator()
    {
        if (animator == null || playerController == null) return;

        // Скорость для 2D Blend Tree
        animator.SetFloat(VelocityXHash, playerController.InputX);
        animator.SetFloat(VelocityYHash, playerController.InputY);

        bool grounded = playerController.IsGrounded;
        animator.SetBool(IsGroundedHash, grounded);

        bool jumpedThisFrame = playerController.JumpTriggered;

        if (jumpedThisFrame)
        {
            if (grounded)
                animator.SetTrigger(JumpHash);
            playerController.ResetJumpTrigger();
        }

        // Когда персонаж стоит на земле, «зависший» триггер Jump не должен
        // срабатывать повторно (иначе прыжок зацикливается на склонах/камнях).
        // Но не сбрасываем триггер в том же кадре, когда он только что поставлен.
        if (grounded && !jumpedThisFrame)
            animator.ResetTrigger(JumpHash);
    }
}
