using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class CargoRequirement
{
    public ItemType type;
    [Min(1)] public int quantity=1;
    public CargoRequirement() { }
    public CargoRequirement(ItemType product,int count) { type=product;quantity=count; }
}

[Serializable]
public sealed class CargoOrder
{
    public List<CargoRequirement> requirements=new List<CargoRequirement>();
    [Tooltip("Orders sharing a wave are meant to appear together. Negative (older levels): the wave after the previous Order's. The game still shows one Order at a time.")]
    public int wave=-1;
}

public enum CargoDestination { Order, Storage, Overflow }

// Immutable-by-convention receipt of a committed transaction, never a second logical Item.
public sealed class CargoRoute
{
    public string session;
    public long receipt;
    public int previousQuantity, newQuantity;
    public bool orderComplete;
    public long token;
    public ItemType type;
    public Sprite sprite;
    public Vector3 sourceWorld;
    public int sourceSlot=-1,destinationSlot=-1,requirementIndex=-1,orderIndex;
    public CargoDestination destination;
    public CargoRequirement[] orderSnapshot;
    public CargoRequirement[] beforeSnapshot;
}

public sealed class StoredCargo
{
    public long token;
    public ItemType type;
    public Sprite sprite;
}
