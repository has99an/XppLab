using System.Text.Json;

namespace XppLab.Interpreter;

/// <summary>
/// Educational, versioned fictional F&O dataset. All rows are fabricated.
/// Default company is USMF; CEEU provides a second company to demonstrate company scoping.
/// </summary>
public static class SandboxFixtures
{
    public const string CurrentVersion = "2026.1";
    public const string DefaultCompany = "USMF";

    public static readonly string[] Tables = { "CustTable", "SalesTable", "SalesLine", "InventTable" };

    public static readonly Dictionary<string, string[]> TableFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CustTable"] = new[] { "AccountNum", "CustGroup", "CreditMax", "DataAreaId" },
        ["SalesTable"] = new[] { "SalesId", "CustAccount", "SalesStatus", "DataAreaId" },
        ["SalesLine"] = new[] { "SalesId", "LineNum", "ItemId", "SalesQty", "SalesPrice", "DataAreaId" },
        ["InventTable"] = new[] { "ItemId", "ItemName", "DataAreaId" }
    };

    public static Dictionary<string, List<Dictionary<string, RuntimeValue>>> CreateRows()
    {
        static Dictionary<string, RuntimeValue> Row(params (string Key, RuntimeValue Val)[] values)
        {
            var d = new Dictionary<string, RuntimeValue>(StringComparer.OrdinalIgnoreCase);
            foreach (var (k, v) in values) d[k] = v;
            return d;
        }
        static RuntimeValue S(string v) => new StrValue(v);
        static RuntimeValue I(int v) => new IntValue(v);
        static RuntimeValue R(decimal v) => new RealValue(v);

        return new Dictionary<string, List<Dictionary<string, RuntimeValue>>>(StringComparer.OrdinalIgnoreCase)
        {
            ["CustTable"] = new()
            {
                Row(("AccountNum", S("1001")), ("CustGroup", S("10")), ("CreditMax", R(5000m)), ("DataAreaId", S("USMF"))),
                Row(("AccountNum", S("1002")), ("CustGroup", S("10")), ("CreditMax", R(12000m)), ("DataAreaId", S("USMF"))),
                Row(("AccountNum", S("1003")), ("CustGroup", S("20")), ("CreditMax", R(2500m)), ("DataAreaId", S("USMF"))),
                Row(("AccountNum", S("1004")), ("CustGroup", S("20")), ("CreditMax", R(0m)), ("DataAreaId", S("USMF"))),
                Row(("AccountNum", S("1005")), ("CustGroup", S("")), ("CreditMax", R(750m)), ("DataAreaId", S("USMF"))),
                Row(("AccountNum", S("2001")), ("CustGroup", S("10")), ("CreditMax", R(9000m)), ("DataAreaId", S("CEEU"))),
                Row(("AccountNum", S("2002")), ("CustGroup", S("30")), ("CreditMax", R(15000m)), ("DataAreaId", S("CEEU")))
            },
            ["SalesTable"] = new()
            {
                Row(("SalesId", S("SO-1001")), ("CustAccount", S("1001")), ("SalesStatus", S("Open")), ("DataAreaId", S("USMF"))),
                Row(("SalesId", S("SO-1002")), ("CustAccount", S("1001")), ("SalesStatus", S("Invoiced")), ("DataAreaId", S("USMF"))),
                Row(("SalesId", S("SO-1003")), ("CustAccount", S("1002")), ("SalesStatus", S("Open")), ("DataAreaId", S("USMF"))),
                Row(("SalesId", S("SO-1004")), ("CustAccount", S("1003")), ("SalesStatus", S("Open")), ("DataAreaId", S("USMF"))),
                Row(("SalesId", S("SO-1005")), ("CustAccount", S("1004")), ("SalesStatus", S("Canceled")), ("DataAreaId", S("USMF"))),
                Row(("SalesId", S("SO-2001")), ("CustAccount", S("2001")), ("SalesStatus", S("Open")), ("DataAreaId", S("CEEU")))
            },
            ["SalesLine"] = new()
            {
                Row(("SalesId", S("SO-1001")), ("LineNum", I(1)), ("ItemId", S("ITEM-A")), ("SalesQty", I(2)), ("SalesPrice", R(125.50m)), ("DataAreaId", S("USMF"))),
                Row(("SalesId", S("SO-1001")), ("LineNum", I(2)), ("ItemId", S("ITEM-B")), ("SalesQty", I(5)), ("SalesPrice", R(40.00m)), ("DataAreaId", S("USMF"))),
                Row(("SalesId", S("SO-1002")), ("LineNum", I(1)), ("ItemId", S("ITEM-A")), ("SalesQty", I(1)), ("SalesPrice", R(130.00m)), ("DataAreaId", S("USMF"))),
                Row(("SalesId", S("SO-1003")), ("LineNum", I(1)), ("ItemId", S("ITEM-C")), ("SalesQty", I(3)), ("SalesPrice", R(75.25m)), ("DataAreaId", S("USMF"))),
                Row(("SalesId", S("SO-1003")), ("LineNum", I(2)), ("ItemId", S("ITEM-A")), ("SalesQty", I(10)), ("SalesPrice", R(120.00m)), ("DataAreaId", S("USMF"))),
                Row(("SalesId", S("SO-1004")), ("LineNum", I(1)), ("ItemId", S("ITEM-B")), ("SalesQty", I(1)), ("SalesPrice", R(40.00m)), ("DataAreaId", S("USMF"))),
                Row(("SalesId", S("SO-1005")), ("LineNum", I(1)), ("ItemId", S("ITEM-C")), ("SalesQty", I(4)), ("SalesPrice", R(75.25m)), ("DataAreaId", S("USMF"))),
                Row(("SalesId", S("SO-2001")), ("LineNum", I(1)), ("ItemId", S("ITEM-EU")), ("SalesQty", I(2)), ("SalesPrice", R(200.00m)), ("DataAreaId", S("CEEU")))
            },
            ["InventTable"] = new()
            {
                Row(("ItemId", S("ITEM-A")), ("ItemName", S("Field Gear")), ("DataAreaId", S("USMF"))),
                Row(("ItemId", S("ITEM-B")), ("ItemName", S("Canvas Satchel")), ("DataAreaId", S("USMF"))),
                Row(("ItemId", S("ITEM-C")), ("ItemName", S("Trail Flask")), ("DataAreaId", S("USMF"))),
                Row(("ItemId", S("ITEM-EU")), ("ItemName", S("Alpine Lamp")), ("DataAreaId", S("CEEU")))
            }
        };
    }

    public static IReadOnlyList<Dictionary<string, object>> TableAsJsonObjects(string table)
    {
        if (!TableFields.TryGetValue(table, out var fields))
            return Array.Empty<Dictionary<string, object>>();
        var rows = CreateRows()[table];
        return rows.Select(r => fields.ToDictionary(f => f, f => r.TryGetValue(f, out var v) ? JsonValue(v) : (object)""))
            .ToList();
    }

    private static object JsonValue(RuntimeValue value) => value switch
    {
        IntValue i => i.Value,
        Int64Value i => i.Value,
        RealValue r => r.Value,
        BoolValue b => b.Value,
        _ => value.Display()
    };
}

/// <summary>Per-run mutable in-memory copy of the fictional dataset, with snapshot transactions.</summary>
public sealed class SandboxDatabase
{
    private readonly Dictionary<string, List<Dictionary<string, RuntimeValue>>> _rows;
    private readonly Stack<Dictionary<string, List<Dictionary<string, RuntimeValue>>>> _snapshots = new();
    public string Company { get; private set; }

    public SandboxDatabase(string company = SandboxFixtures.DefaultCompany)
    {
        _rows = SandboxFixtures.CreateRows();
        Company = company;
    }

    public void ChangeCompany(string company) => Company = company;

    public IReadOnlyList<Dictionary<string, RuntimeValue>> Rows(string table)
    {
        if (!_rows.TryGetValue(table, out var list))
            return Array.Empty<Dictionary<string, RuntimeValue>>();
        return list.Where(r => !r.TryGetValue("DataAreaId", out var company) ||
                               company.Display().Equals(Company, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public Dictionary<string, RuntimeValue>? FindFirst(string table, Func<Dictionary<string, RuntimeValue>, bool> predicate)
        => Rows(table).FirstOrDefault(predicate);

    public void Insert(string table, Dictionary<string, RuntimeValue> row)
    {
        if (!_rows.TryGetValue(table, out var list)) return;
        if (list.Count >= ExecutionBudget.MaxCollectionSize) return;
        if (!row.ContainsKey("DataAreaId")) row["DataAreaId"] = new StrValue(Company);
        list.Add(row);
    }

    public void Update(string table, IReadOnlyCollection<string> keyFields, Dictionary<string, RuntimeValue> row)
    {
        if (!_rows.TryGetValue(table, out var list)) return;
        foreach (var existing in list)
        {
            if (!existing.TryGetValue("DataAreaId", out var c) || !c.Display().Equals(Company, StringComparison.OrdinalIgnoreCase)) continue;
            if (keyFields.All(k => existing.TryGetValue(k, out var a) && row.TryGetValue(k, out var b) && a.Display() == b.Display()))
            {
                foreach (var kv in row) existing[kv.Key] = kv.Value;
                return;
            }
        }
    }

    public void Delete(string table, IReadOnlyCollection<string> keyFields, Dictionary<string, RuntimeValue> row)
    {
        if (!_rows.TryGetValue(table, out var list)) return;
        list.RemoveAll(existing =>
            (!existing.TryGetValue("DataAreaId", out var c) || c.Display().Equals(Company, StringComparison.OrdinalIgnoreCase)) &&
            keyFields.All(k => existing.TryGetValue(k, out var a) && row.TryGetValue(k, out var b) && a.Display() == b.Display()));
    }

    public void BeginTransaction()
    {
        var copy = new Dictionary<string, List<Dictionary<string, RuntimeValue>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (table, list) in _rows)
            copy[table] = list.Select(r => new Dictionary<string, RuntimeValue>(r, StringComparer.OrdinalIgnoreCase)).ToList();
        _snapshots.Push(copy);
    }

    public void Commit()
    {
        if (_snapshots.Count > 0) _snapshots.Pop();
    }

    public void Abort()
    {
        if (_snapshots.Count == 0) return;
        var snapshot = _snapshots.Pop();
        _rows.Clear();
        foreach (var (table, list) in snapshot) _rows[table] = list;
    }

    public void RollbackAll()
    {
        while (_snapshots.Count > 0) Abort();
    }
}
