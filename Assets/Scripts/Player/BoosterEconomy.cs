namespace CosmicCargo.Player
{
    public enum BoosterKind { Undo, Shuffle, ExtraSlot }

    public static class BoosterEconomy
    {
        // Release balance defaults, kept in one place.
        public const int StartingCoins = 100;
        public const int FirstClearCoins = 25;
        public const int MaximumHearts = 5;
        public const int HeartPeriodSeconds = 20 * 60;
        public const bool ChargeOnFailure = true;
        public const int HeartPurchasePrice = 25, DailyHeartPurchaseLimit = 5;
        public const int UndoPrice = 50, ShufflePrice = 75, ExtraSlotPrice = 75;
        public const int InitialUndo = 1, InitialShuffle = 1, InitialExtraSlot = 1;
        public const int Count = 3;

        public static bool IsValid(BoosterKind kind) => (uint)kind < Count;
        public static string Name(BoosterKind kind) => kind == BoosterKind.ExtraSlot ? "Extra Slot" : kind.ToString();
        public static int Price(BoosterKind kind) => kind switch
        {
            BoosterKind.Undo => UndoPrice,
            BoosterKind.Shuffle => ShufflePrice,
            BoosterKind.ExtraSlot => ExtraSlotPrice,
            _ => 0
        };
        // New profiles receive the initial charge at each existing unlock, not at creation.
        internal static int[] InitialInventory() => new int[Count];
        internal static int UnlockGrant(BoosterKind kind) => kind == BoosterKind.Undo ? InitialUndo :
            kind == BoosterKind.Shuffle ? InitialShuffle : InitialExtraSlot;
    }
}
