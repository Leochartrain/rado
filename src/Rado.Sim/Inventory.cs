namespace Rado.Sim;

/// <summary>What one square of a bag holds: nothing when the count is 0. Wear goes from 0, new, to 1, broken.</summary>
public readonly record struct Pile(Item Item, int Count, float Wear = 0)
{
    public bool Empty => Count <= 0;
}

/// <summary>What a thing is to whoever carries it.</summary>
public static class Items
{
    /// <summary>Tools, instruments and things worn: one to a square.</summary>
    public static bool IsGear(Item i) => i is >= Item.Hook and <= Item.Flippers;
    /// <summary>How many share one square.</summary>
    public static int Stack(Item i) => IsGear(i) ? 1 : 20;
    /// <summary>Kept at hand: held, eaten or drunk.</summary>
    public static bool Handy(Item i) => IsGear(i) || i is Item.Bait or Item.CatchNet or Item.Bottle or Item.SeaWater || Recipes.Quench(i) > 0 || Recipes.Meal(i) != null;
    /// <summary>How many times it serves before it breaks. 0: it does not wear.</summary>
    public static int Uses(Item i) => i switch { Item.Hook => 200, Item.IronHook => 700, Item.Spear => 40, Item.IronSpear => 160, Item.Axe => 60, Item.IronAxe => 260, Item.Rod => 40, Item.Bow => 90, Item.Shovel => 160, _ => 0 };
    /// <summary>Health taken by a blow. The hook, for want of better, takes 1.</summary>
    public static int Bite(Item? i) => i switch { Item.IronArrow => 5, Item.IronSpear => 4, Item.Arrow => 3, Item.Spear or Item.IronAxe => 2, _ => 1 };
    /// <summary>What a stroke of the axe takes off a trunk. A palm holds for four, a tree of the jungle for six.</summary>
    public static int Edge(Item i) => i switch { Item.Axe => 1, Item.IronAxe => 2, _ => 0 };
    /// <summary>The square of the body where it is worn, -1 for the rest: head, back, side, feet, chest.</summary>
    public static int WornAt(Item i) => i switch { Item.DiveLamp => 0, Item.Backpack => 1, Item.AirFlask => 2, Item.Flippers => 3, Item.LeatherVest => 4, _ => -1 };
    public const int WornRoom = 5;
    public static readonly IReadOnlyList<Item> Loose = [.. Enum.GetValues<Item>().Where(i => !IsGear(i))];
}

/// <summary>
/// Squares in a row, each with some of one thing (ADR 0014). The player's bag begins with the bar, what is at hand;
/// a chest has none.
/// </summary>
public sealed class Inventory(int size, int bar = 0, Func<int>? open = null, Func<Item, int, bool>? accepts = null)
{
    /// <summary>The player's bag: the bar, the pockets, and what a backpack adds.</summary>
    public const int BarRoom = 10, PocketRoom = 15, PackRoom = 10;

    Pile[] _squares = new Pile[size];
    int _hand;

    public int Size => _squares.Length;
    public int Bar => bar;
    /// <summary>The square of the bar in the player's hand.</summary>
    public int Hand { get => _hand; set => _hand = Math.Clamp(value, 0, Math.Max(0, bar - 1)); }
    public Pile InHand => At(_hand);
    public Pile At(int square) => (uint)square < _squares.Length ? _squares[square] : default;
    /// <summary>Squares that take something new: those of a backpack only while it is worn.</summary>
    public bool IsOpen(int square) => (uint)square < _squares.Length && (open == null || square < open() || square >= size);
    bool Takes(Item i, int square) => IsOpen(square) && (accepts == null || accepts(i, square));

    public int this[Item i]
    {
        get
        {
            int n = 0;
            foreach (var p in _squares) if (p.Item == i) n += p.Count;
            return n;
        }
    }
    /// <summary>Everything in it, whatever the square.</summary>
    public IReadOnlyDictionary<Item, int> Counts => _squares.Where(p => !p.Empty).GroupBy(p => p.Item).ToDictionary(g => g.Key, g => g.Sum(p => p.Count));
    public bool IsEmpty => _squares.All(p => p.Empty);

    /// <summary>Room for how many more of these.</summary>
    public int RoomFor(Item item)
    {
        int room = 0, stack = Items.Stack(item);
        for (int s = 0; s < Size; s++)
            if (Takes(item, s)) room += _squares[s].Empty ? stack : _squares[s].Item == item ? Math.Max(0, stack - _squares[s].Count) : 0;
        return room;
    }

    /// <summary>Puts things away, on top of the same ones first. Returns how many found no room.</summary>
    public int Add(Item item, int n = 1, float wear = 0)
    {
        int stack = Items.Stack(item);
        for (int s = 0; s < Size && n > 0; s++)
        {
            var p = _squares[s];
            if (p.Empty || p.Item != item || p.Count >= stack || !Takes(item, s)) continue;
            int k = Math.Min(n, stack - p.Count);
            _squares[s] = p with { Count = p.Count + k };
            n -= k;
        }
        // Then the first empty square: what is handled every minute goes to the bar, the rest to the pockets.
        int first = Items.Handy(item) ? 0 : bar;
        for (int k = 0; k < Size && n > 0; k++)
        {
            int s = (first + k) % Size;
            if (!_squares[s].Empty || !Takes(item, s)) continue;
            int some = Math.Min(n, stack);
            _squares[s] = new(item, some, wear);
            n -= some;
        }
        return n;
    }

    public bool Has(IReadOnlyList<(Item item, int n)> cost) => cost.All(c => this[c.item] >= c.n);

    /// <summary>All of it or nothing. The bar is used last.</summary>
    public bool TryTake(IReadOnlyList<(Item item, int n)> cost)
    {
        if (!Has(cost)) return false;
        foreach (var (item, n) in cost)
            for (int s = Size - 1, left = n; s >= 0 && left > 0; s--)
                if (_squares[s].Item == item) left -= TakeAt(s, left).Count;
        return true;
    }

    /// <summary>Takes up to n things out of one square.</summary>
    public Pile TakeAt(int square, int n)
    {
        var p = At(square);
        n = Math.Min(n, p.Count);
        if (n <= 0) return default;
        _squares[square] = n == p.Count ? default : p with { Count = p.Count - n };
        return p with { Count = n };
    }

    /// <summary>One of the things in a square becomes another: a bottle is filled, or emptied. In place if it was alone. False when there is no room for it.</summary>
    public bool Turn(int square, Item into)
    {
        var p = At(square);
        if (p.Empty) return false;
        _squares[square] = p.Count == 1 ? new(into, 1) : p with { Count = p.Count - 1 };
        if (p.Count == 1 || Add(into) == 0) return true;
        _squares[square] = p;
        return false;
    }

    /// <summary>The same for as many as n of them, wherever they are. Returns how many.</summary>
    public int TurnAll(Item from, Item into, int n)
    {
        int done = 0;
        for (int s = 0; s < Size; s++)
            while (done < n && _squares[s] is { Empty: false } p && p.Item == from && Turn(s, into)) done++;
        return done;
    }

    /// <summary>Takes this thing in hand if it is on the bar.</summary>
    public bool Grab(Item item)
    {
        for (int s = 0; s < bar; s++) if (_squares[s] is { Empty: false } p && p.Item == item) { _hand = s; return true; }
        return false;
    }

    /// <summary>One more use of a tool, the one in hand first. True when it has just broken.</summary>
    public bool WearOut(Item tool)
    {
        int s = InHand is { Empty: false } held && held.Item == tool ? _hand : Array.FindIndex(_squares, p => !p.Empty && p.Item == tool);
        if (s < 0 || Items.Uses(tool) == 0) return false;
        var worn = _squares[s] with { Wear = _squares[s].Wear + 1f / Items.Uses(tool) };
        bool broken = worn.Wear > 0.9999f;
        _squares[s] = broken ? default : worn;
        return broken;
    }

    /// <summary>Puts some of a square down on another: on top of the same thing, in an empty one, or in exchange for what is there.</summary>
    public static bool Move(Inventory from, int a, Inventory to, int b, int n)
    {
        var (p, q) = (from.At(a), to.At(b));
        if (p.Empty || from == to && a == b || !to.Takes(p.Item, b)) return false;
        n = Math.Clamp(n, 1, p.Count);
        if (q.Empty || q.Item == p.Item && Items.Stack(p.Item) > 1)
        {
            n = Math.Min(n, Math.Max(Items.Stack(p.Item), q.Empty ? n : 0) - q.Count);
            if (n <= 0) return false;
            from.TakeAt(a, n);
            to._squares[b] = new(p.Item, q.Count + n, p.Wear);
            return true;
        }
        if (n < p.Count || !from.Takes(q.Item, a)) return false; // half a pile cannot be swapped
        (from._squares[a], to._squares[b]) = (q, p);
        return true;
    }

    /// <summary>Sends a whole square to another bag, or from the bar to the pockets and back.</summary>
    public static bool Send(Inventory from, int a, Inventory to)
    {
        var p = from.At(a);
        if (p.Empty) return false;
        if (from != to)
        {
            int left = to.Add(p.Item, p.Count, p.Wear);
            from._squares[a] = left == 0 ? default : p with { Count = left };
            return left < p.Count;
        }
        bool atHand = a < from.Bar;
        for (int s = atHand ? from.Bar : 0; s < (atHand ? from.Size : from.Bar); s++)
            if (from._squares[s].Empty && from.Takes(p.Item, s)) return Move(from, a, from, s, p.Count);
        return false;
    }

    /// <summary>Tidies up, bar aside: piles of the same thing together, in the order of the list of things.</summary>
    public void Sort()
    {
        var tidy = Copy();
        Array.Clear(tidy._squares, bar, size - bar);
        foreach (var same in _squares[bar..size].Where(p => !p.Empty).GroupBy(p => (p.Item, p.Wear)).OrderBy(g => g.Key))
        {
            var (item, wear) = same.Key;
            int left = same.Sum(p => p.Count);
            for (int s = bar; s < size && left > 0; s++)
            {
                if (!tidy._squares[s].Empty || !tidy.Takes(item, s)) continue;
                int some = Math.Min(left, Items.Stack(item));
                tidy._squares[s] = new(item, some, wear);
                left -= some;
            }
            if (left > 0) return;
        }
        _squares = tidy._squares;
    }

    public Inventory Copy() => new(size, bar, open, accepts) { _squares = [.. _squares], _hand = _hand };

    /// <summary>For tests and staged scenes: a boundless pile of each loose thing, in squares of their own past the end.</summary>
    internal void Stage(int n) => _squares = [.. _squares[..size], .. Items.Loose.Select(i => new Pile(i, n))];

    /// <summary>Empty squares at the end are left out.</summary>
    internal List<Pile?> Save()
    {
        int last = Array.FindLastIndex(_squares, p => !p.Empty);
        return [.. _squares.Take(last + 1).Select(p => p.Empty ? (Pile?)null : p)];
    }

    internal void Load(List<Pile?> squares)
    {
        _squares = new Pile[Math.Max(size, squares.Count)];
        for (int s = 0; s < squares.Count; s++) _squares[s] = squares[s] ?? default;
    }
}
