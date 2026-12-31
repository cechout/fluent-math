using System.Collections.Generic;
using FluentMath.Persistence.Models;

namespace FluentMath.Persistence.Services
{
    // the window state service:
    // holds the saved bounds of every window in memory and saves every change, debounced
    public class WindowStateService
    {
        // === fields ===

        // by window key, e.g. "Main"
        private readonly Dictionary<string, WindowState> _states = new Dictionary<string, WindowState>();


        // === singleton instance ===

        public static WindowStateService Instance { get; } = new WindowStateService();


        // === constructor ===

        private WindowStateService() { }


        // === public api ===

        // the saved bounds of a window; null when the window has never been saved
        public WindowState? GetState(string windowKey)
        {
            return _states.TryGetValue(windowKey, out WindowState? state) ? state : null;
        }

        public void SetState(string windowKey, WindowState state)
        {
            _states[windowKey] = state;
            PersistenceService.Instance.SaveWindowStatesDebounced(_states);
        }

        // takes over the loaded window bounds
        public void LoadFromDisk(Dictionary<string, WindowState> loaded)
        {
            _states.Clear();
            foreach (KeyValuePair<string, WindowState> pair in loaded)
            {
                _states[pair.Key] = pair.Value;
            }
        }
    }
}
