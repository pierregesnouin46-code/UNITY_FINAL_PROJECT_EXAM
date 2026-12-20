using UnityEngine;

public class AnimatorSfx : StateMachineBehaviour
{
    [Tooltip("Son joué quand l'Animator entre dans cet état")]
    public Sfx son;

    public override void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        AudioManager.Joue(son);
    }
}