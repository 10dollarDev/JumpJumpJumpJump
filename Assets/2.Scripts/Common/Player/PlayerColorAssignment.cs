using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace JumpJumpJumpJump.Networking
{
    // The character owns and replicates the list. Only the host appends or resets entries.
    internal sealed class PlayerColorAssignment
    {
        internal const int ColorCount = 4;
        private const Key PrimaryKey = Key.Space;
        private const Key ExtraKey = Key.F;
        internal static readonly string PrimaryKeyLabel = PrimaryKey.ToString();
        internal static readonly string ExtraKeyLabel = ExtraKey.ToString();

        private readonly RoomConnection room;
        private readonly NetworkList<byte> bindings;
        private readonly SharedJumpInputGate primaryGate = new();
        private readonly SharedJumpInputGate extraGate = new();
        private bool primaryHeld;
        private bool extraHeld;

        internal event Action<bool, bool> AssignmentRequested;
        internal event Action<bool> SetupRequested;
        internal event Action<bool, bool> InputChanged;

        internal PlayerColorAssignment(RoomConnection room, NetworkList<byte> bindings)
        {
            this.room = room;
            this.bindings = bindings;
        }

        internal bool Enabled => room && room.AssignColorsByInput;
        internal int Count => bindings.Count;
        internal bool Complete => Count == ColorCount;
        internal int ActiveColorCount => Complete ? ColorCount : room ? room.Players.Count : 0;

        // Keep one Space slot for every participant, even when F is pressed first.
        internal int RemainingExtras
        {
            get
            {
                int remaining = ColorCount - room.Players.Count;
                for (int i = 0; i < Count; i++)
                    if (UsesExtraKey(i)) remaining--;
                return Math.Max(0, remaining);
            }
        }

        // List order is red, blue, yellow, green. Each seat has two distinct bindings.
        private static byte Binding(int seat, bool extra) => (byte)(seat * 2 + (extra ? 1 : 0));

        internal int SeatForColor(int slot)
        {
            if (Count == 0) return slot;
            return slot >= 0 && slot < Count ? bindings[slot] / 2 : -1;
        }

        internal bool UsesExtraKey(int slot) => slot >= 0 && slot < Count && (bindings[slot] & 1) != 0;

        internal int FindColor(int seat, bool extra)
        {
            if (seat < 0) return -1;
            if (Count == 0) return extra ? -1 : seat;
            return bindings.IndexOf(Binding(seat, extra));
        }

        internal int LocalSlot(bool extra)
        {
            if (!room) return -1;
            for (int i = 0; i < room.Players.Count; i++)
                if (room.Players[i].IsLocal) return FindColor(i, extra);
            return -1;
        }

        internal bool PrepareStage(IReadOnlyList<ulong> roster, bool samePlayers, bool needsAllColors)
        {
            primaryGate.SetPlayers(roster);
            extraGate.SetPlayers(roster);
            bool fill = !Enabled && needsAllColors && (roster.Count is 2 or 3);
            if (!Enabled && !fill || !samePlayers || !Complete) bindings.Clear();
            // Space takes the first colors in seat order, F takes the rest from the first seat.
            if (fill && !Complete)
                for (int slot = 0; slot < ColorCount; slot++)
                    bindings.Add(Binding(slot % roster.Count, slot >= roster.Count));
            return Enabled && !Complete;
        }

        // English because the legacy status text has no Korean glyphs.
        internal string LocalKeyHint()
        {
            int players = room ? room.Players.Count : 0;
            if (players == ColorCount) return "";
            if (players is < 2 or > ColorCount) return "2 to 4 players required";
            int primary = LocalSlot(false), extra = LocalSlot(true);
            string hint = primary < 0 ? "" : $"{PrimaryKeyLabel}: {(JumpPlayerColor)primary}";
            return extra < 0 ? hint : $"{hint}    {ExtraKeyLabel}: {(JumpPlayerColor)extra}".TrimStart();
        }

        internal void Claim(int seat, bool extra)
        {
            if (!Enabled || Complete || seat < 0 || seat >= room.Players.Count) return;
            if (extra && RemainingExtras == 0) return;
            byte binding = Binding(seat, extra);
            if (!bindings.Contains(binding)) bindings.Add(binding);
        }

        internal void ClearPressed()
        {
            primaryGate.ClearPressed();
            extraGate.ClearPressed();
        }

        internal bool TryResolveInput(ulong sender, uint sequence, uint window, uint currentWindow,
            bool pressed, bool extra, out int slot)
        {
            slot = -1;
            var gate = extra ? extraGate : primaryGate;
            if (!gate.TryAccept(sender, sequence, window, currentWindow, pressed, out int seat)) return false;
            slot = FindColor(seat, extra);
            return slot >= 0;
        }

        internal void PollInput(SharedGamePhase phase, bool gameplayEnabled)
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !room || room.IsMenuPaused || !room.IsGameReady) return;
            var primary = keyboard[PrimaryKey];
            var extra = keyboard[ExtraKey];
            if (phase == SharedGamePhase.AssigningColors)
            {
                // A fourth claim and the host's start confirmation must be separate presses.
                if (primary.wasPressedThisFrame) AssignmentRequested?.Invoke(false, Complete);
                if (extra.wasPressedThisFrame && !Complete) AssignmentRequested?.Invoke(true, false);
                return;
            }
            if (phase == SharedGamePhase.WaitingForStageSetup)
            {
                if (primary.wasPressedThisFrame && LocalSlot(false) >= 0) SetupRequested?.Invoke(false);
                else if (extra.wasPressedThisFrame && LocalSlot(true) >= 0) SetupRequested?.Invoke(true);
                return;
            }
            if (!gameplayEnabled) return;
            ReadKey(primary, false, ref primaryHeld);
            if (Complete) ReadKey(extra, true, ref extraHeld);
        }

        private void ReadKey(KeyControl key, bool extra, ref bool held)
        {
            if (key.wasPressedThisFrame && LocalSlot(extra) >= 0)
            {
                held = true;
                InputChanged?.Invoke(true, extra);
            }
            if (key.wasReleasedThisFrame && held)
            {
                held = false;
                InputChanged?.Invoke(false, extra);
            }
        }

        internal void ResetLocalInput(bool sendReleases = false)
        {
            if (sendReleases && primaryHeld) InputChanged?.Invoke(false, false);
            if (sendReleases && extraHeld) InputChanged?.Invoke(false, true);
            primaryHeld = extraHeld = false;
        }
    }
}
