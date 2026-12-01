using UnityEngine;

// On-screen button state, read by PlayerController alongside the keyboard.
public static class TouchInput
{
    public static bool Left, Right, Down, Shoot;
    static bool jumpQueued;

    public static void QueueJump() => jumpQueued = true;
    public static bool ConsumeJump() { bool j = jumpQueued; jumpQueued = false; return j; }
    public static void Clear() { Left = Right = Down = Shoot = jumpQueued = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Clear();
}
