using System;

namespace SymphonyLight.App
{
    /// <summary>
    /// Single authority for the light's power state. Every power change goes
    /// through here so <see cref="AppState.PowerOn"/>, the Colour page button
    /// and the <c>0x01</c> frame always describe the same command.
    /// </summary>
    public static class PowerState
    {
        /// <summary>Raised after <see cref="AppState.PowerOn"/> changes.</summary>
        public static event Action? Changed;

        public static void NotifyChanged() => Changed?.Invoke();

        /// <summary>
        /// Turns the light on if it was off, persists the flag and sends one
        /// power-on frame. Returns true when a frame was written.
        /// </summary>
        public static bool EnsureOn(BleService ble)
        {
            var state = StateService.Current;
            if (state.PowerOn) return false;

            state.PowerOn = true;
            StateService.SaveAsync();
            Changed?.Invoke();
            _ = ble.SendAsync(Frame.Power(true), "power on");
            return true;
        }

        /// <summary>Sets the flag to the exact value written to the light.</summary>
        public static void Set(BleService ble, bool on)
        {
            var state = StateService.Current;
            state.PowerOn = on;
            StateService.SaveAsync();
            Changed?.Invoke();
            _ = ble.SendAsync(Frame.Power(on), on ? "power on" : "power off");
        }
    }
}
