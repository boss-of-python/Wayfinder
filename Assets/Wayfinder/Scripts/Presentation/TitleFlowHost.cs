using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.Platform;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Title → Save Slots (§13.1). Three slots with New / Continue / Delete; replacing or deleting
    /// an occupied slot needs a second confirming tap (§17.5). New games are saved before the
    /// slice scene loads. The proving ground remains available as a separate test rig.
    /// Status: implemented; compiled headlessly, type-checked against the Unity API and built into the APK by
    /// CI. Nothing here has been exercised on a device yet — see Docs/DEVICE_CHECKLIST.md.
    /// </summary>
    public sealed class TitleFlowHost : MonoBehaviour
    {
        public const string SliceScene = "VerticalSlice";
        public const string ProvingGroundScene = "PhysicsTestGround";

        CampaignHost _host;
        RectTransform _root;
        RectTransform _slotCard;
        RectTransform _slotPanel;
        Text _status;
        int _pendingConfirmSlot = -1;
        string _pendingConfirmAction = string.Empty;
        /// <summary>The two-tap delete guard (§17.5): armed on the first tap, expires on its own.</summary>
        readonly SlotDeleteGuard _deleteGuard = new SlotDeleteGuard();
        bool _hardcore;
        Button _hardcoreButton;

        void Start()
        {
            Time.timeScale = 1f;
            _host = CampaignHost.Instance;
            _root = PrototypeUi.CreateRoot("Title UI");
            // Phase I5: the title is a frosted card over the live sky, and the slots are one larger card beneath it.
            PrototypeUi.Panel(_root, "Title Card", new Vector2(.06f, .68f), new Vector2(.94f, .99f));
            _slotCard = PrototypeUi.Panel(_root, "Slot Card", new Vector2(.02f, .19f), new Vector2(.98f, .69f));
            PrototypeUi.Label(_root, "WAYFINDER\nThe Quiet Frontier", new Vector2(.1f, .79f), new Vector2(.9f, .965f), 40);
            _status = PrototypeUi.Label(_root, "", new Vector2(.06f, .70f), new Vector2(.94f, .785f), 18,
                UiTone.Accent);
            _hardcoreButton = PrototypeUi.Button(_root, HardcoreLabel(),
                new Vector2(.30f, .20f), new Vector2(.70f, .29f));
            AccessibleControl.Apply(_hardcoreButton, "title.hardcore", _root.GetComponentInParent<Canvas>());
            _hardcoreButton.onClick.AddListener(() =>
            {
                _hardcore = !_hardcore;
                var label = _hardcoreButton.GetComponentInChildren<Text>(true);
                if (label != null) label.text = HardcoreLabel();
            });
            PrototypeUi.Button(_root, "Open proving ground", new Vector2(.30f, .10f), new Vector2(.70f, .19f))
                .onClick.AddListener(() => SceneManager.LoadScene(ProvingGroundScene));
            PrototypeUi.Label(_root, "Offline • No ads • No purchases • Greybox vertical slice", new Vector2(.1f, .01f),
                new Vector2(.9f, .09f), 16);
            if (!_host.Ready)
            {
                _status.text = "Campaign content unavailable: " + _host.ContentError;
                return;
            }
            RebuildSlots();
        }

        void Update()
        {
            // The arm for a slot delete expires by itself, so the confirmation cannot be left standing.
            if (_deleteGuard.Tick(Time.unscaledDeltaTime).Changed)
            {
                if (_status != null) _status.text = string.Empty;
                RebuildSlots();
            }
        }

        void RebuildSlots()
        {
            if (_slotPanel != null) Destroy(_slotPanel.gameObject);
            _slotPanel = PrototypeUi.Rect("Save Slots", _slotCard != null ? _slotCard : _root,
                new Vector2(.03f, .04f), new Vector2(.97f, .96f));
            var canvas = _slotPanel.GetComponentInParent<Canvas>();
            for (int slot = 0; slot < 3; slot++)
            {
                float top = 1f - slot / 3f, bottom = top - 1f / 3f + .02f;
                var row = PrototypeUi.Panel(_slotPanel, "Slot " + slot, new Vector2(0f, bottom),
                    new Vector2(1f, top));
                // The rich card (§13.1): vehicle · biome, Atlas · relays, time, and the hardcore badge, all
                // derived from fields the save already carries (SaveSlotCardModel is pure and unit-tested).
                var card = SaveSlotCardModel.FromSummary(_host.Peek(slot), _deleteGuard.IsArmedFor(slot));
                var text = new System.Text.StringBuilder(card.Heading);
                text.Append(" · ").Append(card.ProfileLine);
                text.Append("\n").Append(card.ProgressLine).Append(" · ").Append(card.PlaytimeLine);
                if (card.Badge.Length > 0) text.Append(" ").Append(card.Badge);
                if (card.DeletePrompt.Length > 0) text.Append("\n").Append(card.DeletePrompt);
                PrototypeUi.Label(row, text.ToString(), new Vector2(0f, 0f), new Vector2(.52f, 1f), 18);
                int captured = slot;
                bool confirmNew = _pendingConfirmSlot == slot && _pendingConfirmAction == "new";
                bool confirmDelete = _deleteGuard.IsArmedFor(slot);
                var newGame = PrototypeUi.Button(row,
                    confirmNew ? Loc.Get("title.replace_save", "Replace save?") : Loc.Get("title.new_game", "New game"),
                    new Vector2(.53f, .1f), new Vector2(.68f, .9f));
                newGame.onClick.AddListener(() => OnNew(captured, card.HasSave || _host.Peek(captured).Occupied));
                AccessibleControl.Apply(newGame, "title.new_game", canvas);
                var cont = PrototypeUi.Button(row, Loc.Get("title.continue", "Continue"),
                    new Vector2(.69f, .1f), new Vector2(.84f, .9f));
                cont.interactable = card.HasSave;
                cont.onClick.AddListener(() => OnContinue(captured));
                AccessibleControl.Apply(cont, "title.continue", canvas);
                var del = PrototypeUi.Button(row,
                    confirmDelete ? Loc.Get("title.delete_confirm", "Delete?") : Loc.Get("title.delete", "Delete"),
                    new Vector2(.85f, .1f), new Vector2(1f, .9f));
                del.interactable = card.HasSave;
                del.onClick.AddListener(() => OnDelete(captured));
            }
        }

        string HardcoreLabel() => _hardcore
            ? Loc.Get("title.hardcore.on", "Hardcore: ON (25% more fuel, no fast travel)")
            : Loc.Get("title.hardcore.off", "Hardcore: off");

        void OnNew(int slot, bool occupied)
        {
            _deleteGuard.Reset();     // tapping anything else disarms a pending delete
            if (occupied && !(_pendingConfirmSlot == slot && _pendingConfirmAction == "new"))
            {
                Arm(slot, "new", $"Slot {slot + 1} has a save. Tap \"Replace save?\" to overwrite it.");
                return;
            }
            Disarm();
            // Phase F4.5: the opt-in Hardcore Expedition applies only to the save being created.
            var result = _host.StartNew(slot, GameMode.Expedition, _hardcore, confirmedOverwrite: true);
            if (result.Playable) SceneManager.LoadScene(SliceScene);
            else if (result.Status == CampaignOpenStatus.SchemaTooNew)
            {
                // A newer build's save is read-only for this one; refusing here keeps its files intact.
                _status.text = "This slot holds a save from a newer version. It is read-only and was not replaced.";
                UiTheme.Status(_status, failed: true, succeeded: false);
                RebuildSlots();
            }
            else
            {
                _status.text = "Could not create the save: " + result.Detail
                    + " — nothing was overwritten in memory; try again.";
                UiTheme.Status(_status, failed: true, succeeded: false);
            }
        }

        void OnContinue(int slot)
        {
            _deleteGuard.Reset();
            Disarm();
            var result = _host.Continue(slot);
            if (!result.Playable)
            {
                _status.text = result.Status == CampaignOpenStatus.SchemaTooNew
                    ? "This save was made by a newer version; it is kept read-only."
                    : "Could not load: " + result.Detail;
                UiTheme.Status(_status, failed: true, succeeded: false);
                RebuildSlots();
                return;
            }
            if (result.Status == CampaignOpenStatus.LoadedBackup)
                Debug.LogWarning("[Wayfinder] Loaded backup save: " + result.Detail);
            SceneManager.LoadScene(SliceScene);
        }

        void OnDelete(int slot)
        {
            Disarm();
            _pendingConfirmAction = string.Empty;
            // §17.5 through SlotDeleteGuard: the first tap arms, the second (on the same slot) deletes, and any
            // other tap, a cancel or four seconds of nothing disarms it again.
            var decision = _deleteGuard.Tap(slot);
            if (!decision.Delete)
            {
                _status.text = SaveSlotCardModel.Build(
                    new SaveSlotCardInput { SlotIndex = slot, HasSave = true }, deleteArmed: true).DeletePrompt;
                RebuildSlots();
                return;
            }
            _host.DeleteSlot(slot);
            UiTheme.Status(_status, failed: false, succeeded: true);
            _status.text = Loc.Format("title.slot.delete_done", "Slot {0} deleted",
                (slot + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            RebuildSlots();
        }

        void Arm(int slot, string action, string message)
        {
            _pendingConfirmSlot = slot;
            _pendingConfirmAction = action;
            _status.text = message;
            UiTheme.Accent(_status);
            RebuildSlots();
        }

        void Disarm()
        {
            _pendingConfirmSlot = -1;
            _pendingConfirmAction = string.Empty;
        }

        void OnDestroy() => _deleteGuard.Reset();
    }
}
