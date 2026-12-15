using System;

namespace CosmicCargo.Player
{
    public sealed partial class PlayerService
    {
        // Daily claims and Coin purchases share midnight UTC. A backward clock never resets quota.
        public int HeartPurchasesRemaining
        {
            get
            {
                long day = Now() / DailyRewardConfig.SecondsPerDay;
                if (day < state.heartPurchaseDay) return 0;
                return BoosterEconomy.DailyHeartPurchaseLimit - (day == state.heartPurchaseDay ? state.heartPurchases : 0);
            }
        }

        public int PendingDailyHearts => state.pendingDailyHearts;

        public PlayerResult PurchaseHeart(string purchaseId)
        {
            if (!PlayerSave.ValidClaimId(purchaseId)) return PlayerResult.Invalid;
            string receipt = "heart:v3:" + purchaseId;
            if (!PlayerSave.ValidClaimId(receipt)) return PlayerResult.Invalid;
            if (state.claims.Exists(x => x.source == RewardSource.ShopSpend && x.id == receipt))
                return PlayerResult.Duplicate;
            if (HeartPurchasesRemaining <= 0) return PlayerResult.Ineligible;
            if (!CanAfford(BoosterEconomy.HeartPurchasePrice)) return PlayerResult.Insufficient;
            var next = state.Copy();
            long now = Now();
            AdvanceHearts(next, now);
            if (next.hearts >= MaxHearts) return PlayerResult.Ineligible;
            next.hearts++;
            if (next.hearts == MaxHearts) next.heartAnchorUtc = now;
            long day = now / DailyRewardConfig.SecondsPerDay;
            next.heartPurchases = day == next.heartPurchaseDay ? next.heartPurchases + 1 : 1;
            next.heartPurchaseDay = day;
            ApplyCoins(next, RewardSource.ShopSpend, receipt, -BoosterEconomy.HeartPurchasePrice);
            return Commit(next);
        }

        // Explicit redemption of already earned reward; never advances dailyLastDay/dailyClaims.
        public PlayerResult RedeemPendingDailyHeart()
        {
            if (state.pendingDailyHearts <= 0) return PlayerResult.Ineligible;
            var next = state.Copy();
            long now = Now();
            AdvanceHearts(next, now);
            if (next.hearts >= MaxHearts) return PlayerResult.Ineligible;
            next.hearts++;
            next.pendingDailyHearts--;
            if (next.hearts == MaxHearts) next.heartAnchorUtc = now;
            return Commit(next);
        }
    }
}
