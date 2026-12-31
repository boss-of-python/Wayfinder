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
        RectTransform _slotPanel;
        Text _status;
        int _pendingConfirmSlot = -1;
        string _pendingConfirmAction = string.Empty;
        bool _hardcore;
        Button _hardcoreButton;

        void Start()
        {
            Time.timeScale = 1f;
            _host = CampaignHost.Instance;
            _root = PrototypeUi.CreateRoot("Title UI");
            PrototypeUi.Label(_root, "WAYFINDER\nThe Quiet Frontier", new Vector2(.1f, .78f), new Vector2(.9f, .97f), 40);
            _status = PrototypeUi.Label(_root, "", new Vector2(.05f, .70f), new Vector2(.95f, .78f), 18);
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

        void RebuildSlots()
        {
            if (_slotPanel != null) Destroy(_slotPanel.gameObject);
            _slotPanel = PrototypeUi.Rect("Save Slots", _root, new Vector2(.05f, .21f), new Vector2(.95f, .69f));
            var canvas = _slotPanel.GetComponentInParent<Canvas>();
            for (int slot = 0; slot < 3; slot++)
            {
                float top = 1f - slot / 3f, bottom = top - 1f / 3f + .02f;
                var row = PrototypeUi.Rect("Slot " + slot, _slotPanel, new Vector2(0f, bottom), new Vector2(1f, top));
                var card = _host.Peek(slot);
                string text = card.HasSave
                    ? Loc.Format("title.slot", "Slot {0}", slot + 1) +
                      $" · {card.BankedSalvage} Salvage · {card.CompletedMissions} missions · {card.LandmarksDiscovered} landmarks" +
                      (card.ExpeditionActive ? " · expedition in progress" : "")
                    : Loc.Format("title.slot", "Slot {0}", slot + 1) + " · " +
                      Loc.Get("title.empty_slot", "Empty slot");
                PrototypeUi.Label(row, text, new Vector2(0f, 0f), new Vector2(.52f, 1f), 18);
                int captured = slot;
                bool confirmNew = _pendingConfirmSlot == slot && _pendingConfirmAction == "new";
                bool confirmDelete = _pendingConfirmSlot == slot && _pendingConfirmAction == "delete";
                var newGame = PrototypeUi.Button(row, confirmNew ? "Replace save?" : Loc.Get("title.new_game", "New game"),
                    new Vector2(.53f, .1f), new Vector2(.68f, .9f));
                newGame.onClick.AddListener(() => OnNew(captured, card.HasSave));
                AccessibleControl.Apply(newGame, "title.new_game", canvas);
                var cont = PrototypeUi.Button(row, Loc.Get("title.continue", "Continue"),
                    new Vector2(.69f, .1f), new Vector2(.84f, .9f));
                cont.interactable = card.HasSave;
                cont.onClick.AddListener(() => OnContinue(captured));
                AccessibleControl.Apply(cont, "title.continue", canvas);
                var del = PrototypeUi.Button(row, confirmDelete ? "Delete?" : "Delete", new Vector2(.85f, .1f), new Vector2(1f, .9f));
                del.interactable = card.HasSave;
                del.onClick.AddListener(() => OnDelete(captured));
            }
        }

        string HardcoreLabel() => _hardcore
            ? Loc.Get("title.hardcore.on", "Hardcore: ON (25% more fuel, no fast travel)")
            : Loc.Get("title.hardcore.off", "Hardcore: off");

        void OnNew(int slot, bool occupied)
        {
            if (occupied && !(_pendingConfirmSlot == slot && _pendingConfirmAction == "new"))
            {
                Arm(slot, "new", $"Slot {slot + 1} has a save. Tap \"Replace save?\" to overwrite it.");
                return;
            }
            Disarm();
            // Phase F4.5: the opt-in Hardcore Expedition applies only to the save being created.
            var result = _host.StartNew(slot, GameMode.Expedition, _hardcore);
            if (result.Playable) SceneManager.LoadScene(SliceScene);
            else _status.text = "Could not create the save: " + result.Detail + " — nothing was overwritten in memory; try again.";
        }

        void OnContinue(int slot)
        {
            Disarm();
            var result = _host.Continue(slot);
            if (!result.Playable)
            {
                _status.text = result.Status == CampaignOpenStatus.SchemaTooNew
                    ? "This save was made by a newer version; it is kept read-only."
                    : "Could not load: " + result.Detail;
                RebuildSlots();
                return;
            }
            if (result.Status == CampaignOpenStatus.LoadedBackup)
                Debug.LogWarning("[Wayfinder] Loaded backup save: " + result.Detail);
            SceneManager.LoadScene(SliceScene);
        }

        void OnDelete(int slot)
        {
            if (!(_pendingConfirmSlot == slot && _pendingConfirmAction == "delete"))
            {
                Arm(slot, "delete", $"Tap \"Delete?\" again to permanently delete slot {slot + 1}.");
                return;
            }
            Disarm();
            _host.DeleteSlot(slot);
            _status.text = $"Slot {slot + 1} deleted.";
            RebuildSlots();
        }

        void Arm(int slot, string action, string message)
        {
            _pendingConfirmSlot = slot;
            _pendingConfirmAction = action;
            _status.text = message;
            RebuildSlots();
        }

        void Disarm()
        {
            _pendingConfirmSlot = -1;
            _pendingConfirmAction = string.Empty;
        }
    }
}
