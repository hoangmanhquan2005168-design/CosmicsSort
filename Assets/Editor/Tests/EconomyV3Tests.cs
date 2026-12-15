using System;
using System.IO;
using System.Linq;
using System.Reflection;
using CosmicCargo.Player;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

// All profiles live in a fresh temporary directory; no PlayerPrefs or production session is used.
public sealed class EconomyV3Tests
{
    private string directory;
    private long now;
    private LevelCatalog catalog;
    private PlayerService player;
    private LevelData[] levels;
    private DailyRewardConfig daily;
    private LevelChestConfig chest;
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [SetUp] public void SetUp()
    {
        directory = Path.Combine(Path.GetTempPath(), "CosmicCargo-EconomyV3-" + Guid.NewGuid().ToString("N"));
        now = 20000L * 86400;
        levels = Enumerable.Range(1, 50).Select(i => { var x = ScriptableObject.CreateInstance<LevelData>(); x.levelNumber = i; return x; }).ToArray();
        SetCatalog(10);
        daily = ScriptableObject.CreateInstance<DailyRewardConfig>();
        daily.schedule = new[] { Coin(15), Coin(20), new DailyRewardItem { kind = DailyRewardKind.Heart, amount = 1 }, Coin(25),
            new DailyRewardItem { kind = DailyRewardKind.Booster, booster = BoosterKind.Undo, amount = 1 }, Coin(30),
            new DailyRewardItem { kind = DailyRewardKind.Booster, booster = BoosterKind.Shuffle, amount = 1 } };
        chest = ScriptableObject.CreateInstance<LevelChestConfig>();
        Reload();
    }
    [TearDown] public void TearDown()
    {
        foreach (var level in levels) UnityEngine.Object.DestroyImmediate(level);
        UnityEngine.Object.DestroyImmediate(daily); UnityEngine.Object.DestroyImmediate(chest);
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
        else if (File.Exists(directory)) File.Delete(directory);
    }
    private static DailyRewardItem Coin(int amount) => new DailyRewardItem { kind = DailyRewardKind.Coins, amount = amount };
    private void SetCatalog(int count) => catalog = new LevelCatalog(Enumerable.Range(1, count).Select(i => (i, levels[i - 1])).ToArray());
    private void Reload() => player = new PlayerService(directory, catalog,
        new PlayerEconomyPolicy(5, 1200, _ => BoosterEconomy.FirstClearCoins, BoosterEconomy.StartingCoins, true), () => now);
    private PlayerResult Invoke(string method, params object[] args) => (PlayerResult)typeof(PlayerService).GetMethod(method, Any).Invoke(player, args);
    private void Clear(int through) { for (int i = 1; i <= through; i++) Assert.AreEqual(PlayerResult.Applied, player.CompleteLevel(i, 3, 1000)); }
    private void Fund(int amount = 1000) => Assert.AreEqual(PlayerResult.Applied, player.GrantCoins(RewardSource.ApprovedGrant, Guid.NewGuid().ToString("N"), amount, true));
    private void ClaimDay() => Assert.AreEqual(PlayerResult.Applied, player.ClaimDailyReward(daily, player.GetDailyReward(daily)));
    private PlayerResult Chest(int milestone) => Invoke("OpenLevelChest", chest, milestone);

    [Test] public void NewPlayerDefaults() { Assert.AreEqual(100, player.Coins); Assert.AreEqual(5, player.Hearts); Assert.AreEqual(0, player.BoosterQuantity(BoosterKind.Undo)); }
    [Test] public void ExistingBalancesSurviveRestart() { Fund(); player.SpendHearts(2); Reload(); Assert.AreEqual(1100, player.Coins); Assert.AreEqual(3, player.Hearts); }
    [Test] public void FirstClearExactlyOnceAndReplayZero() { Clear(1); Assert.AreEqual(125, player.Coins); player.CompleteLevel(1, 3, 900); player.CompleteLevel(1, 3, 900); Reload(); Assert.AreEqual(125, player.Coins); }
    [Test] public void StarsDoNotMultiplyCoins() { player.CompleteLevel(1, 1, 1000); player.CompleteLevel(1, 3, 900); Assert.AreEqual(125, player.Coins); Assert.AreEqual(3, player.BestFor(1).Value.bestStars); }
    [Test] public void OrdinaryBonusDisabled() { Clear(1); Assert.AreEqual(PlayerResult.Ineligible, Invoke("ClaimWinBonus", 1, 5)); Assert.AreEqual(125, player.Coins); }
    [Test] public void FinalFailureChargedOnce() { Assert.AreEqual(PlayerResult.Applied, player.RecordFailedAttempt("attempt")); Assert.AreEqual(PlayerResult.Duplicate, player.RecordFailedAttempt("attempt")); Reload(); Assert.AreEqual(PlayerResult.Duplicate, player.RecordFailedAttempt("attempt")); Assert.AreEqual(4, player.Hearts); }
    [Test] public void WinDoesNotSpendHeart() { Clear(2); Assert.AreEqual(5, player.Hearts); }
    [Test] public void RecoveryPreservesPartialAndOfflineProgress() { player.SpendHearts(3); now += 600; player.ReconcileHearts(); Assert.AreEqual(600, player.SecondsToNextHeart); Reload(); now += 1800; player.ReconcileHearts(); Assert.AreEqual(4, player.Hearts); now += 300; Assert.AreEqual(900, player.SecondsToNextHeart); }
    [Test] public void RecoveryCapsAndDoesNotBankFullTime() { player.SpendHearts(1); now += 12000; player.ReconcileHearts(); Assert.AreEqual(5, player.Hearts); player.SpendHearts(1); Assert.AreEqual(1200, player.SecondsToNextHeart); }
    [Test] public void HeartPurchaseAtomicAndDuplicateSafe() { player.SpendHearts(1); Assert.AreEqual(PlayerResult.Applied, player.PurchaseHeart("buy")); Assert.AreEqual(75, player.Coins); Assert.AreEqual(5, player.Hearts); Assert.AreEqual(4, player.HeartPurchasesRemaining); Reload(); Assert.AreEqual(PlayerResult.Duplicate, player.PurchaseHeart("buy")); Assert.AreEqual(75, player.Coins); }
    [Test] public void HeartDailyLimitAndMidnightReset() { Fund(); for (int i = 0; i < 5; i++) { player.SpendHearts(1); Assert.AreEqual(PlayerResult.Applied, player.PurchaseHeart("buy" + i)); } player.SpendHearts(1); int balance = player.Coins; Assert.AreEqual(PlayerResult.Ineligible, player.PurchaseHeart("six")); Assert.AreEqual(balance, player.Coins); now += 86400; Assert.AreEqual(5, player.HeartPurchasesRemaining); player.SpendHearts(1); Assert.AreEqual(PlayerResult.Applied, player.PurchaseHeart("next")); }
    [Test] public void FullHeartPurchaseNoMutation() { long revision = player.Revision; Assert.AreEqual(PlayerResult.Ineligible, player.PurchaseHeart("full")); Assert.AreEqual(revision, player.Revision); Assert.AreEqual(100, player.Coins); Assert.AreEqual(5, player.HeartPurchasesRemaining); }
    [Test] public void InsufficientHeartPurchaseNoMutation() { player.SpendCoins("empty", 100); player.SpendHearts(1); long revision = player.Revision; Assert.AreEqual(PlayerResult.Insufficient, player.PurchaseHeart("poor")); Assert.AreEqual(revision, player.Revision); Assert.AreEqual(5, player.HeartPurchasesRemaining); }
    [Test] public void ClockRollbackDoesNotResetQuota() { player.SpendHearts(1); player.PurchaseHeart("a"); now -= 86400; Assert.AreEqual(0, player.HeartPurchasesRemaining); Assert.AreEqual(PlayerResult.Ineligible, player.PurchaseHeart("b")); }
    [Test] public void NaturalRecoveryDoesNotConsumeQuota() { player.SpendHearts(2); now += 2400; player.ReconcileHearts(); Assert.AreEqual(5, player.HeartPurchasesRemaining); }
    [Test] public void UnlockGrantsOneChargeAtExistingMilestones() { Clear(2); Assert.AreEqual(0, player.BoosterQuantity(BoosterKind.Undo)); player.CompleteLevel(3, 3, 1000); Assert.AreEqual(1, player.BoosterQuantity(BoosterKind.Undo)); player.CompleteLevel(4, 3, 1000); player.CompleteLevel(5, 3, 1000); Assert.AreEqual(1, player.BoosterQuantity(BoosterKind.ExtraSlot)); player.CompleteLevel(6, 3, 1000); player.CompleteLevel(7, 3, 1000); Assert.AreEqual(1, player.BoosterQuantity(BoosterKind.Shuffle)); Reload(); player.CompleteLevel(7, 3, 900); Assert.AreEqual(1, player.BoosterQuantity(BoosterKind.Shuffle)); }
    [TestCase(BoosterKind.Undo, 50)] [TestCase(BoosterKind.Shuffle, 75)] [TestCase(BoosterKind.ExtraSlot, 75)]
    public void BoosterPricesAndDuplicatePurchase(BoosterKind kind, int price) { Clear(7); int before = player.Coins, inventory = player.BoosterQuantity(kind); Assert.AreEqual(price, BoosterEconomy.Price(kind)); Assert.AreEqual(PlayerResult.Applied, player.PurchaseBooster(kind, "b")); Assert.AreEqual(PlayerResult.Duplicate, player.PurchaseBooster(kind, "b")); Assert.AreEqual(before - price, player.Coins); Assert.AreEqual(inventory + 1, player.BoosterQuantity(kind)); }
    [Test] public void LockedBoosterCannotBuyOrUse() { Assert.AreEqual(PlayerResult.Locked, player.PurchaseBooster(BoosterKind.Undo, "b")); Assert.AreEqual(PlayerResult.Locked, Invoke("ConsumeBooster", BoosterKind.Undo, (Action)(() => Assert.Fail()), 4)); }
    [Test] public void TutorialSeparateFromOrdinaryInventory() { Clear(3); int runs = 0; Assert.AreEqual(PlayerResult.Applied, Invoke("ConsumeBoosterTutorial", BoosterKind.Undo, (Action)(() => runs++), 4)); Assert.AreEqual(1, player.BoosterQuantity(BoosterKind.Undo)); Reload(); Assert.AreEqual(PlayerResult.Locked, Invoke("ConsumeBoosterTutorial", BoosterKind.Undo, (Action)(() => runs++), 4)); Assert.AreEqual(1, runs); }
    [Test] public void SuccessfulOrdinaryUseConsumesOne() { Clear(3); int runs = 0; Assert.AreEqual(PlayerResult.Applied, Invoke("ConsumeBooster", BoosterKind.Undo, (Action)(() => runs++), 4)); Assert.AreEqual(0, player.BoosterQuantity(BoosterKind.Undo)); Assert.AreEqual(1, runs); }
    [Test] public void NullOrUnavailableUseDoesNotConsume() { Clear(3); Assert.AreEqual(PlayerResult.Invalid, Invoke("ConsumeBooster", BoosterKind.Undo, null, 4)); Assert.AreEqual(1, player.BoosterQuantity(BoosterKind.Undo)); Assert.AreEqual(PlayerResult.Locked, Invoke("ConsumeBooster", BoosterKind.Undo, (Action)(() => Assert.Fail()), 3)); }
    [Test] public void DailyScheduleAndTwoCyclesBudget() { int coins = player.Coins; for (int i = 0; i < 14; i++) { ClaimDay(); now += 86400; } Assert.AreEqual(180, player.Coins - coins); Assert.AreEqual(2, player.BoosterQuantity(BoosterKind.Undo)); Assert.AreEqual(2, player.BoosterQuantity(BoosterKind.Shuffle)); Assert.AreEqual(2, player.PendingDailyHearts); }
    [Test] public void DailyDuplicateAndMissedDayPersist() { var offer = player.GetDailyReward(daily); player.ClaimDailyReward(daily, offer); Assert.AreEqual(PlayerResult.Duplicate, player.ClaimDailyReward(daily, offer)); now += 4 * 86400; Reload(); Assert.AreEqual(1, player.GetDailyReward(daily).Collected); ClaimDay(); Assert.AreEqual(135, player.Coins); }
    [Test] public void PendingHeartRedemptionDoesNotAdvanceDailyOrQuota() { ClaimDay(); now += 86400; ClaimDay(); now += 86400; ClaimDay(); Reload(); Assert.AreEqual(1, player.PendingDailyHearts); Assert.AreEqual(PlayerResult.Ineligible, player.RedeemPendingDailyHeart()); player.SpendHearts(1); int collected = player.GetDailyReward(daily).Collected; Assert.AreEqual(PlayerResult.Applied, player.RedeemPendingDailyHeart()); Assert.AreEqual(collected, player.GetDailyReward(daily).Collected); Assert.AreEqual(0, player.PendingDailyHearts); Assert.AreEqual(5, player.HeartPurchasesRemaining); Assert.AreEqual(PlayerResult.Ineligible, player.RedeemPendingDailyHeart()); }
    [Test] public void DailyHeartGrantsBelowCapacity() { ClaimDay(); now += 86400; ClaimDay(); now += 86400; player.SpendHearts(2); ClaimDay(); Assert.AreEqual(4, player.Hearts); Assert.AreEqual(0, player.PendingDailyHearts); }
    [Test] public void ChestFiveAndTenClaimOnce() { Clear(5); Assert.AreEqual(PlayerResult.Applied, Chest(5)); Assert.AreEqual(2, player.BoosterQuantity(BoosterKind.Undo)); Assert.AreEqual(PlayerResult.Duplicate, Chest(5)); for (int i = 6; i <= 10; i++) player.CompleteLevel(i, 3, 1000); int before = player.Coins; Assert.AreEqual(PlayerResult.Applied, Chest(10)); Reload(); Assert.AreEqual(PlayerResult.Duplicate, Chest(10)); Assert.AreEqual(before + 50, player.Coins); Assert.AreEqual(LevelAccess.Unavailable, player.AccessTo(11)); Assert.AreEqual(PlayerResult.Ineligible, Chest(15)); }
    [Test] public void ReplayDoesNotAdvanceChest() { Clear(1); for (int i = 0; i < 8; i++) player.CompleteLevel(1, 3, 900 - i); Assert.AreEqual(PlayerResult.Ineligible, Chest(5)); }
    [Test] public void ExactFiftyLevelReferenceBudget() { SetCatalog(50); Reload(); Clear(50); for (int m = 5; m <= 50; m += 5) Assert.AreEqual(PlayerResult.Applied, Chest(m)); for (int i = 0; i < 14; i++) { ClaimDay(); now += 86400; } Assert.AreEqual(1830, player.Coins); Assert.AreEqual(5, player.BoosterQuantity(BoosterKind.Undo)); Assert.AreEqual(3, player.BoosterQuantity(BoosterKind.ExtraSlot)); Assert.AreEqual(5, player.BoosterQuantity(BoosterKind.Shuffle)); }
    [Test] public void LegacyMigrationIdempotentAndPreservesInventory() { Clear(7); var path = Directory.GetFiles(directory, "player-*.json").OrderByDescending(p => JObject.Parse(File.ReadAllText(p))["revision"].Value<long>()).First(); var json = JObject.Parse(File.ReadAllText(path)); json["version"] = 5; json["coins"] = 987; json["boosters"] = new JArray(9, 8, 7); foreach (var field in new[] { "heartPurchaseDay", "heartPurchases", "pendingDailyHearts", "boosterUnlockGrants", "chestMilestones" }) json.Remove(field); File.WriteAllText(path, json.ToString()); Reload(); Assert.AreEqual(987, player.Coins); Assert.AreEqual(9, player.BoosterQuantity(BoosterKind.Undo)); player.CompleteLevel(8, 3, 1000); Reload(); Assert.AreEqual(1012, player.Coins); Assert.AreEqual(9, player.BoosterQuantity(BoosterKind.Undo)); Assert.AreEqual(8, player.BoosterQuantity(BoosterKind.Shuffle)); }
    [Test] public void InterruptedInactiveSlotRecoversDurableState() { Fund(); var files = Directory.GetFiles(directory, "player-*.json"); var old = files.OrderBy(p => JObject.Parse(File.ReadAllText(p))["revision"].Value<long>()).First(); File.WriteAllText(old, "{interrupted"); Reload(); Assert.AreEqual(SaveLoadStatus.Recovered, player.LoadStatus); Assert.AreEqual(1100, player.Coins); }
    [Test] public void FailedPersistenceDoesNotPublishPurchase() { player.SpendHearts(1); int coins = player.Coins, hearts = player.Hearts; var staged = Path.Combine(directory, "player.pending"); Directory.CreateDirectory(staged); Assert.AreEqual(PlayerResult.SaveFailed, player.PurchaseHeart("fail")); Assert.AreEqual(coins, player.Coins); Assert.AreEqual(hearts, player.Hearts); Assert.AreEqual(5, player.HeartPurchasesRemaining); Directory.Delete(staged); Assert.AreEqual(PlayerResult.Applied, player.PurchaseHeart("fail")); }
    [Test] public void FailedPersistenceDoesNotExecuteBooster() { Clear(3); Directory.CreateDirectory(Path.Combine(directory, "player.pending")); Assert.AreEqual(PlayerResult.SaveFailed, Invoke("ConsumeBooster", BoosterKind.Undo, (Action)(() => Assert.Fail("must not execute")), 4)); Assert.AreEqual(1, player.BoosterQuantity(BoosterKind.Undo)); }
    [Test] public void InvalidQuantitiesAndNegativeBalancesRejected() { Assert.AreEqual(PlayerResult.Invalid, player.SpendCoins("a", -1)); Assert.AreEqual(PlayerResult.Insufficient, player.SpendCoins("b", 101)); Assert.AreEqual(PlayerResult.Invalid, player.SpendHearts(-1)); Assert.AreEqual(100, player.Coins); Assert.AreEqual(5, player.Hearts); }

    [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)] [TestCase(5)]
    public void AllHistoricalSaveVersionsPreserveProgress(int version)
    {
        Clear(3);
        foreach (var path in Directory.GetFiles(directory, "player-*.json"))
        {
            var json = JObject.Parse(File.ReadAllText(path)); json["version"] = version;
            foreach (var field in new[] { "heartPurchaseDay", "heartPurchases", "pendingDailyHearts", "boosterUnlockGrants", "chestMilestones" }) json.Remove(field);
            if (version < 5) { json.Remove("dailyLastDay"); json.Remove("dailyClaims"); }
            if (version < 4) json.Remove("onboarding");
            if (version < 3) { json.Remove("boosters"); json.Remove("failedAttempts"); }
            if (version == 1) { json["heartStartedUtc"] = json["heartAnchorUtc"]; json.Remove("heartAnchorUtc"); }
            File.WriteAllText(path,json.ToString());
        }
        Reload(); Assert.AreEqual(SaveLoadStatus.Migrated, player.LoadStatus);
        Assert.AreEqual(175, player.Coins); Assert.AreEqual(3, player.BestFor(3).Value.bestStars);
        int inventory = player.BoosterQuantity(BoosterKind.Undo);
        player.CompleteLevel(4, 3, 1000); Reload(); Assert.AreEqual(200, player.Coins);
        Assert.AreEqual(inventory, player.BoosterQuantity(BoosterKind.Undo));
    }
    [Test] public void FailedDailySaveDoesNotAdvanceOrGrant() { Directory.CreateDirectory(Path.Combine(directory,"player.pending")); Assert.AreEqual(PlayerResult.SaveFailed, player.ClaimDailyReward(daily,player.GetDailyReward(daily))); Assert.AreEqual(100,player.Coins); Assert.AreEqual(0,player.GetDailyReward(daily).Collected); }
    [Test] public void FailedChestSaveDoesNotGrantOrMarkClaimed() { Clear(5); Directory.CreateDirectory(Path.Combine(directory,"player.pending")); Assert.AreEqual(PlayerResult.SaveFailed,Chest(5)); Assert.AreEqual(1,player.BoosterQuantity(BoosterKind.Undo)); Directory.Delete(Path.Combine(directory,"player.pending")); Assert.AreEqual(PlayerResult.Applied,Chest(5)); }
    [Test] public void InvalidOrCanceledTutorialDoesNotConsumeFreeUse() { Clear(3); Assert.AreEqual(PlayerResult.Invalid,Invoke("ConsumeBoosterTutorial",BoosterKind.Undo,null,4)); Assert.AreEqual(PlayerResult.Applied,Invoke("ConsumeBoosterTutorial",BoosterKind.Undo,(Action)(()=>{}),4)); }
    [Test] public void ReviveRewardCallbackIsSingleUseAndFailureIsRetryable()
    {
        var flow=new CosmicCargo.Revive.ReviveFlow(1,60);
        Assert.IsTrue(flow.TryOffer(true)); Assert.IsTrue(flow.BeginAd());
        Assert.AreEqual(0,flow.OnAdResult(CosmicCargo.Ads.RewardedAdResult.Failed));
        Assert.IsTrue(flow.BeginAd()); Assert.AreEqual(60,flow.OnAdResult(CosmicCargo.Ads.RewardedAdResult.Rewarded));
        Assert.AreEqual(0,flow.OnAdResult(CosmicCargo.Ads.RewardedAdResult.Rewarded)); Assert.IsFalse(flow.TryOffer(true));
        Assert.AreEqual(5,player.Hearts);
    }

    private DailyRewardState PrepareInfiniteHeartDay()
    {
        ClaimDay(); now += 86400; ClaimDay(); now += 86400;
        daily.schedule[2] = new DailyRewardItem { kind = DailyRewardKind.InfiniteHeart, amount = 5 };
        return player.GetDailyReward(daily);
    }

    [Test] public void InfiniteDailyStartsImmediatelyForExactlyFiveHours()
    {
        var offer = PrepareInfiniteHeartDay();
        Assert.AreEqual(PlayerResult.Applied, player.ClaimDailyReward(daily, offer));
        Assert.IsTrue(player.InfiniteHeartActive);
        Assert.AreEqual(18000, player.InfiniteHeartSecondsRemaining);
        Assert.AreEqual("5h", daily.schedule[2].QuantityLabel);
        now += 17999; Assert.AreEqual(1, player.InfiniteHeartSecondsRemaining);
        now++; Assert.IsFalse(player.InfiniteHeartActive);
    }

    [Test] public void InfiniteHeartPersistsOfflineAndDuplicateClaimCannotExtendIt()
    {
        var offer = PrepareInfiniteHeartDay(); player.ClaimDailyReward(daily, offer);
        now += 3600; Reload();
        Assert.AreEqual(14400, player.InfiniteHeartSecondsRemaining);
        Assert.AreEqual(PlayerResult.Duplicate, player.ClaimDailyReward(daily, offer));
        Assert.AreEqual(14400, player.InfiniteHeartSecondsRemaining);
        now += 14400; Reload(); Assert.IsFalse(player.InfiniteHeartActive);
    }

    [Test] public void InfiniteHeartAllowsEntryAtZeroAndFinalFailureDoesNotDebit()
    {
        var offer = PrepareInfiniteHeartDay(); player.SpendHearts(5);
        Assert.IsFalse(player.CanStartLevel);
        player.ClaimDailyReward(daily, offer);
        Assert.IsTrue(player.CanStartLevel);
        Assert.AreEqual(PlayerResult.Applied, player.RecordFailedAttempt("infinite-fail"));
        Assert.AreEqual(PlayerResult.Duplicate, player.RecordFailedAttempt("infinite-fail"));
        Assert.AreEqual(0, player.Hearts);
        Assert.AreEqual(PlayerResult.Unchanged, player.SpendHearts(1));
        Assert.AreEqual(0, player.Hearts);
    }

    [Test] public void OrdinaryRecoveryContinuesDuringInfiniteAndDebitReturnsAfterExpiry()
    {
        var offer = PrepareInfiniteHeartDay(); player.SpendHearts(3);
        player.ClaimDailyReward(daily, offer);
        now += 600; Reload(); Assert.AreEqual(600, player.SecondsToNextHeart);
        now += 600; player.ReconcileHearts(); Assert.AreEqual(3, player.Hearts);
        player.RecordFailedAttempt("free-failure"); Assert.AreEqual(3, player.Hearts);
        now += 16800; player.ReconcileHearts();
        Assert.IsFalse(player.InfiniteHeartActive); Assert.AreEqual(5, player.Hearts);
        player.RecordFailedAttempt("ordinary-failure"); Assert.AreEqual(4, player.Hearts);
    }

    [Test] public void FailedInfiniteDailySaveCannotActivateOrAdvanceCycle()
    {
        var offer = PrepareInfiniteHeartDay();
        Directory.CreateDirectory(Path.Combine(directory, "player.pending"));
        Assert.AreEqual(PlayerResult.SaveFailed, player.ClaimDailyReward(daily, offer));
        Assert.IsFalse(player.InfiniteHeartActive);
        Assert.AreEqual(2, player.GetDailyReward(daily).Collected);
        Directory.Delete(Path.Combine(directory, "player.pending"));
        Assert.AreEqual(PlayerResult.Applied, player.ClaimDailyReward(daily, offer));
        Assert.AreEqual(18000, player.InfiniteHeartSecondsRemaining);
    }

    [Test] public void SchemaSixMigrationPreservesEarnedHeartAndDoesNotRetroactivelyGrantInfinite()
    {
        ClaimDay(); now += 86400; ClaimDay(); now += 86400; ClaimDay();
        foreach (var path in Directory.GetFiles(directory, "player-*.json"))
        {
            var json = JObject.Parse(File.ReadAllText(path));
            json["version"] = 6; json.Remove("infiniteHeartUntilUtc");
            File.WriteAllText(path, json.ToString());
        }
        Reload(); Assert.AreEqual(SaveLoadStatus.Migrated, player.LoadStatus);
        Assert.AreEqual(135, player.Coins); Assert.AreEqual(1, player.PendingDailyHearts);
        Assert.AreEqual(3, player.GetDailyReward(daily).Collected);
        Assert.IsFalse(player.InfiniteHeartActive);
        player.RecordFailedAttempt("migrated-failure"); Reload();
        Assert.AreEqual(4, player.Hearts); Assert.AreEqual(1, player.PendingDailyHearts);
        Assert.IsFalse(player.InfiniteHeartActive);
    }

    [Test] public void InfiniteDailyDoesNotChangeCoinBoosterOrPurchaseQuota()
    {
        var offer = PrepareInfiniteHeartDay(); player.SpendHearts(1); player.PurchaseHeart("before-infinite");
        int coins = player.Coins, quantity = player.BoosterQuantity(BoosterKind.Undo);
        Assert.AreEqual(4, player.HeartPurchasesRemaining);
        player.ClaimDailyReward(daily, offer);
        Assert.AreEqual(coins, player.Coins); Assert.AreEqual(quantity, player.BoosterQuantity(BoosterKind.Undo));
        Assert.AreEqual(4, player.HeartPurchasesRemaining); Assert.AreEqual(5, player.Hearts);
    }
}
