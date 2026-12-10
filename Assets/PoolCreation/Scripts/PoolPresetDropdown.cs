using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PoolCreator
{
    
    public class PoolPresetDropdown : MonoBehaviour
    {
        public PoolBuilderController builderController;
        public TMPro.TMP_Dropdown dropdown;

        void Start()
        {
            if (builderController == null || dropdown == null) return;

            var options = new List<string>();
            if (builderController.availablePresets != null)
            {
                foreach (var preset in builderController.availablePresets)
                {
                    string label = preset != null && !string.IsNullOrEmpty(preset.displayName)
                        ? preset.displayName
                        : "(preset sin nombre)";
                    options.Add(label);
                }
            }

            dropdown.ClearOptions();
            dropdown.AddOptions(options);
            dropdown.onValueChanged.AddListener(builderController.LoadPreset);
        }
    }
}
