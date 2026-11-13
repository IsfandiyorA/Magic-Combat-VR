using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Утилита тактильной отдачи (VR Haptics) для контроллеров Meta Quest 2/3 через UnityEngine.XR.InputDevices.
/// </summary>
public static class VRHaptics
{
    private static float nextLeftContinuousPulseTime;
    private static float nextRightChargePulseTime;

    /// <summary>
    /// Отправляет одиночный тактильный импульс на указанный контроллер (LeftHand или RightHand).
    /// </summary>
    public static void SendPulse(XRNode handNode, float amplitude, float duration)
    {
        InputDevice device = InputDevices.GetDeviceAtXRNode(handNode);
        if (!device.isValid) return;

        if (device.TryGetHapticCapabilities(out HapticCapabilities capabilities) && capabilities.supportsImpulse)
        {
            uint channel = 0u;
            device.SendHapticImpulse(channel, Mathf.Clamp01(amplitude), Mathf.Max(0.01f, duration));
        }
    }

    /// <summary>
    /// Мощная вибрация обеих рук (при блоке удара щитом или получении урона игроком).
    /// </summary>
    public static void SendBothHandsPulse(float amplitude, float duration)
    {
        SendPulse(XRNode.LeftHand, amplitude, duration);
        SendPulse(XRNode.RightHand, amplitude, duration);
    }

    /// <summary>
    /// Нарастающая лёгкая вибрация в правой руке во время физической зарядки фаербола.
    /// </summary>
    public static void PulseRightHandCharge(float chargeRatio01)
    {
        float now = Time.unscaledTime;
        if (now < nextRightChargePulseTime) return;

        nextRightChargePulseTime = now + 0.06f;
        float amp = Mathf.Lerp(0.08f, 0.48f, Mathf.Clamp01(chargeRatio01));
        SendPulse(XRNode.RightHand, amp, 0.065f);
    }

    /// <summary>
    /// Резкий импульс в правой руке в момент броска заряженного фаербола.
    /// </summary>
    public static void PulseRightHandThrow(float chargeRatio01 = 1f)
    {
        float amp = Mathf.Lerp(0.65f, 0.95f, Mathf.Clamp01(chargeRatio01));
        SendPulse(XRNode.RightHand, amp, 0.16f);
    }

    /// <summary>
    /// Непрерывная высокочастотная вибрация в левой руке во время активного потока Молнии.
    /// </summary>
    public static void PulseLeftHandLightning()
    {
        float now = Time.unscaledTime;
        if (now < nextLeftContinuousPulseTime) return;

        nextLeftContinuousPulseTime = now + 0.045f;
        SendPulse(XRNode.LeftHand, 0.38f, 0.055f);
    }

    /// <summary>
    /// Мощная вибрация обеих рук при ударе орка по магическому щиту.
    /// </summary>
    public static void PulseShieldBlock()
    {
        SendBothHandsPulse(0.85f, 0.22f);
    }

    /// <summary>
    /// Мощная вибрация обеих рук при получении прямого урона игроком.
    /// </summary>
    public static void PulsePlayerDamaged()
    {
        SendBothHandsPulse(1.0f, 0.32f);
    }
}
