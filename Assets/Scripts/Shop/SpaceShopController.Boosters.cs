using System;
using CosmicCargo.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Shop
{
    public sealed partial class SpaceShopController
    {
        private TMP_Text dialogTitle, dialogMessage, dismissLabel;
        private string originalTitle, originalMessage, originalDismiss, purchaseId;
        [SerializeField] private Button[] choices;
        [SerializeField] private Button confirm;
        [SerializeField] private RectTransform dismissConfirmPose;
        private BoosterKind selectedBooster;
        private Vector2 dismissPosition, dismissSize;
        private bool selectedHeart;

        private void BindHeartPurchaseButton()
        {
            if (!dialogTitle) return;
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var button in root.GetComponentsInChildren<Button>(true))
                    if (button.name == "HeartPlusButton") button.onClick.AddListener(SelectHeart);
        }

        private void SelectHeart()
        {
            RestoreUnavailableCopy();
            var player = PlayerSession.Data;
            player?.ReconcileHearts();
            selectedHeart = true;
            purchaseId = Guid.NewGuid().ToString("N");
            CosmicCargo.Home.UiText.Write(dialogTitle, "Buy 1 Heart");
            CosmicCargo.Home.UiText.Write(dismissLabel, "Cancel");
            int remaining = player?.HeartPurchasesRemaining ?? 0;
            CosmicCargo.Home.UiText.Write(dialogMessage, $"1 Heart: {BoosterEconomy.HeartPurchasePrice} Coin.\n{remaining}/{BoosterEconomy.DailyHeartPurchaseLimit} purchases left today (00:00 UTC reset)." +
                (player != null && player.Hearts >= player.MaxHearts ? "\nHeart is full." : ""));
            dialogMessage.gameObject.SetActive(true);
            confirm.gameObject.SetActive(true);
            confirm.interactable = player != null && player.CanWrite && player.Hearts < player.MaxHearts &&
                player.CanAfford(BoosterEconomy.HeartPurchasePrice) && remaining > 0;
            var rect = (RectTransform)dismiss.transform;
            rect.anchoredPosition = dismissConfirmPose.anchoredPosition;
            rect.sizeDelta = dismissConfirmPose.sizeDelta;
            OpenDialog();
        }

        private bool BindBoosterDialog()
        {
            if (choices == null || choices.Length != BoosterEconomy.Count || !confirm || !dismissConfirmPose) return false;
            var root = dismiss.transform.parent;
            dialogTitle = root.Find("DialogTitle").GetComponent<TMP_Text>();
            dialogMessage = root.Find("UnavailableMessage").GetComponent<TMP_Text>();
            dismissLabel = dismiss.GetComponentInChildren<TMP_Text>(true);
            originalTitle = dialogTitle.text;
            originalMessage = dialogMessage.text;
            originalDismiss = dismissLabel.text;
            var rect = (RectTransform)dismiss.transform;
            dismissPosition = rect.anchoredPosition;
            dismissSize = rect.sizeDelta;
            for (int i = 0; i < choices.Length; i++)
            {
                var kind = (BoosterKind)i;
                choices[i].onClick.AddListener(() => SelectBooster(kind));
            }
            confirm.onClick.AddListener(ConfirmBoosterPurchase);
            RestoreUnavailableCopy();
            return true;
        }

        private void RestoreUnavailableCopy()
        {
            purchaseId = null;
            selectedHeart = false;
            if (!dialogTitle) return;
            CosmicCargo.Home.UiText.Write(dialogTitle, originalTitle);
            CosmicCargo.Home.UiText.Write(dialogMessage, originalMessage);
            CosmicCargo.Home.UiText.Write(dismissLabel, originalDismiss);
            dialogMessage.gameObject.SetActive(true);
            foreach (var choice in choices) choice.gameObject.SetActive(false);
            confirm.gameObject.SetActive(false);
            var rect = (RectTransform)dismiss.transform;
            rect.anchoredPosition = dismissPosition;
            rect.sizeDelta = dismissSize;
        }

        private void ShowBoosterChoices()
        {
            RestoreUnavailableCopy();
            CosmicCargo.Home.UiText.Write(dialogTitle, "Buy a booster");
            CosmicCargo.Home.UiText.Write(dismissLabel, "Close");
            dialogMessage.gameObject.SetActive(false);
            for (int i = 0; i < choices.Length; i++)
            {
                var kind = (BoosterKind)i;
                var label = choices[i].GetComponentInChildren<TMP_Text>(true);
                CosmicCargo.Home.UiText.Write(label, $"{BoosterEconomy.Name(kind)}\n{BoosterEconomy.Price(kind)} Coin");
                choices[i].gameObject.SetActive(true);
            }
            OpenDialog();
        }

        private void SelectBooster(BoosterKind kind)
        {
            selectedHeart = false;
            selectedBooster = kind;
            purchaseId = Guid.NewGuid().ToString("N");
            CosmicCargo.Home.UiText.Write(dialogTitle, BoosterEconomy.Name(kind));
            CosmicCargo.Home.UiText.Write(dismissLabel, "Cancel");
            int price = BoosterEconomy.Price(kind);
            var player = PlayerSession.Data;
            bool unlocked = player != null && player.IsBoosterUnlocked(kind);
            bool affordable = unlocked && player.CanWrite && player.CanAfford(price);
            CosmicCargo.Home.UiText.Write(dialogMessage, player == null || !player.CanWrite ? "Save unavailable." : !unlocked
                ? $"Unlocks at Level {OnboardingMilestones.UnlockLevel(kind)}." : affordable
                ? $"Buy one charge for {price} coins?" : $"Not enough coins. You need {price} coins.");
            dialogMessage.gameObject.SetActive(true);
            foreach (var choice in choices) choice.gameObject.SetActive(false);
            confirm.gameObject.SetActive(true);
            confirm.interactable = affordable;
            var rect = (RectTransform)dismiss.transform;
            rect.anchoredPosition = dismissConfirmPose.anchoredPosition;
            rect.sizeDelta = dismissConfirmPose.sizeDelta;
        }

        private void ConfirmBoosterPurchase()
        {
            if (purchaseId == null || !confirm.interactable || PlayerSession.Data == null) return;
            var result = selectedHeart ? PlayerSession.Data.PurchaseHeart(purchaseId) : PlayerSession.Data.PurchaseBooster(selectedBooster, purchaseId);
            if (result == PlayerResult.Applied)
                CosmicCargo.Audio.GameAudio.PlayRewardClaim();
            CosmicCargo.Home.UiText.Write(dialogMessage, result switch
            {
                PlayerResult.Applied or PlayerResult.Duplicate => selectedHeart ? "1 Heart added." : $"{BoosterEconomy.Name(selectedBooster)} added to inventory.",
                PlayerResult.Insufficient => "Not enough coins.",
                PlayerResult.Locked => "This booster is still locked.",
                PlayerResult.SaveFailed => "Purchase could not be saved. Try again.",
                PlayerResult.Ineligible when selectedHeart => "Heart is full or today's purchase quota is exhausted.",
                _ => "Purchase unavailable."
            });
            if (result != PlayerResult.SaveFailed)
            {
                purchaseId = null;
                confirm.gameObject.SetActive(false);
                CosmicCargo.Home.UiText.Write(dismissLabel, "OK");
                var rect = (RectTransform)dismiss.transform;
                rect.anchoredPosition = dismissPosition;
                rect.sizeDelta = dismissSize;
            }
        }
    }
}
