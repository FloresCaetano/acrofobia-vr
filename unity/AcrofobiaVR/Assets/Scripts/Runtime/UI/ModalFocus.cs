using System;
using System.Collections.Generic;
using Acrofobia.Player;
using Acrofobia.UI.Spatial;
using UnityEngine;

namespace Acrofobia.UI
{
    /// <summary>
    /// Tracks which windows currently need the pointer. While any is open the cursor is free and the
    /// player rig ignores look and movement; when all close, the cursor is locked again. Windows can ask
    /// to dim the world behind them, which helps the user focus on the question.
    /// </summary>
    public sealed class ModalFocus : MonoBehaviour
    {
        private const float DimSpeed = 2.5f;

        [SerializeField] private PlayerRig playerRig;
        [Tooltip("Veil drawn by the world camera, so it darkens the scene but not the windows.")]
        [SerializeField] private CameraVeil dimVeil;

        private readonly List<object> owners = new();
        private readonly Dictionary<object, float> dims = new();

        public event Action Changed;

        public bool AnyOpen => owners.Count > 0;

        private void Start() => ApplyCursor();

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus) ApplyCursor();
        }

        private void Update()
        {
            if (dimVeil == null) return;
            float target = 0f;
            foreach (float dim in dims.Values) target = Mathf.Max(target, dim);
            if (!Mathf.Approximately(dimVeil.Alpha, target))
            {
                dimVeil.Alpha = Mathf.MoveTowards(dimVeil.Alpha, target, DimSpeed * Time.unscaledDeltaTime);
            }
        }

        /// <param name="owner">The window that takes the focus.</param>
        /// <param name="dim">How much to darken the world behind it, from 0 (not at all) to 1 (black).</param>
        public void Open(object owner, float dim = 0f)
        {
            if (owners.Contains(owner)) return;
            owners.Add(owner);
            if (dim > 0f) dims[owner] = Mathf.Clamp01(dim);
            playerRig.Block(this);
            ApplyCursor();
            Changed?.Invoke();
        }

        public void Close(object owner)
        {
            if (!owners.Remove(owner)) return;
            dims.Remove(owner);
            if (owners.Count == 0) playerRig.Unblock(this);
            ApplyCursor();
            Changed?.Invoke();
        }

        public bool IsOpen(object owner) => owners.Contains(owner);

        /// <summary>The most recently opened window receives keyboard confirmation and value steps.</summary>
        public bool IsTop(object owner) => owners.Count > 0 && ReferenceEquals(owners[^1], owner);

        private void ApplyCursor()
        {
            Cursor.lockState = AnyOpen ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = AnyOpen;
        }
    }
}
