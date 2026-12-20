using UnityEngine;

namespace FinalProject.PlayerCamera
{
    /// <summary>
    /// Contract between the player and anything it can interact with
    /// (doors, levers, pickups, NPCs...). Teammates only need to implement this
    /// interface on their own scripts; PlayerInteractor will find them automatically.
    /// </summary>
    public interface IInteractable
    {
        /// <summary>Text shown to the player, e.g. "Open door".</summary>
        string InteractionPrompt { get; }

        /// <summary>Return false to temporarily refuse the interaction (locked door, cooldown...).</summary>
        bool CanInteract(PlayerInteractor interactor);

        /// <summary>Called when the interaction happens (at the "hand contact" moment of the animation).</summary>
        void Interact(PlayerInteractor interactor);
    }

    /// <summary>Optional: implement to get visual feedback when the player looks at the object.</summary>
    public interface IInteractableHighlight
    {
        void SetHighlighted(bool highlighted);
    }
}
