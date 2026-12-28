using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

// 把自建防具库里缺失的三件单件装备补进 src/MhwSave.Core/Data/armors.json。
// 数据来源：mhdatalab.com 开放数据（https://mhdatalab.com/db/world/equipment/armor.json），
// 站点声明「数据已全部开源，可自由取用」。取这三件是因为存档名字表里有、我们库里没有：
//   头#37  爆碎羽饰           (Pulverizing Feather)
//   头#374 精英·敏捷耳饰阿尔法 (Acrobat Earrings α+)
//   头#463 精英·佯动耳饰阿尔法 (Showman Earrings α+)
// 三件都无套装技能，故 setbonus.json 不需要改；defenseAug 源数据没有，按库里最常见的 +20 估算。

const string ArmorPath = @"E:\Project\MHW_Helper\src\MhwSave.Core\Data\armors.json";

var root = JsonNode.Parse(File.ReadAllText(ArmorPath, Encoding.UTF8)) as JsonArray
           ?? throw new InvalidOperationException("armors.json 顶层不是数组");

JsonObject Piece(string name, int def, int defMax, JsonObject res, JsonArray slots, JsonArray skills) => new()
{
    ["name"] = name,
    ["part"] = "head",
    ["partCn"] = "头",
    ["defense"] = def,
    ["defenseMax"] = defMax,
    ["defenseAug"] = defMax + 20,          // 源数据无此字段，按库内主流差值估算
    ["res"] = res,
    ["slots"] = slots,
    ["skills"] = skills,
    ["materials"] = new JsonArray(),       // 三件都没有制作材料（活动/斗技大会发放）
};

JsonObject Res(int fire, int water, int thunder, int ice, int dragon) => new()
{
    ["fire"] = fire, ["water"] = water, ["thunder"] = thunder, ["ice"] = ice, ["dragon"] = dragon
};

JsonObject Skill(int id, string name, int level) => new() { ["id"] = id, ["name"] = name, ["level"] = level };

var additions = new List<JsonObject>
{
    new()
    {
        ["id"] = 36,
        ["name"] = "爆碎羽饰",
        ["slug"] = "Pulverizing Feather",
        ["rarity"] = 4,
        ["pieces"] = new JsonArray
        {
            Piece("爆碎羽饰", 32, 76, Res(0, 0, 0, 0, 0), new JsonArray(), new JsonArray { Skill(88, "炸弹客", 3) }),
        },
    },
    new()
    {
        ["id"] = 324,
        ["name"] = "精英·敏捷耳饰阿尔法",
        ["slug"] = "Acrobat Earrings α+",
        ["rarity"] = 11,
        ["pieces"] = new JsonArray
        {
            Piece("精英·敏捷耳饰阿尔法", 154, 198, Res(1, 1, 1, 1, 1), new JsonArray { 2, 2, 1 }, new JsonArray { Skill(187, "受身术", 1) }),
        },
    },
    new()
    {
        ["id"] = 413,
        ["name"] = "精英·佯动耳饰阿尔法",
        ["slug"] = "Showman Earrings α+",
        ["rarity"] = 12,
        ["pieces"] = new JsonArray
        {
            Piece("精英·佯动耳饰阿尔法", 162, 200, Res(1, 1, 1, 1, 1), new JsonArray { 2, 2, 1 }, new JsonArray { Skill(184, "佯动攻击", 1) }),
        },
    },
};

int before = root.Count;
var existingIds = root.Select(n => n!["id"]!.GetValue<int>()).ToHashSet();
foreach (var add in additions)
{
    int id = add["id"]!.GetValue<int>();
    if (existingIds.Contains(id)) { Console.WriteLine($"id={id} 已存在，跳过"); continue; }
    root.Add(add);
    Console.WriteLine($"补入 id={id} {add["name"]}");
}

// 按 id 升序重建，保持文件原有顺序习惯（库里 id 就是升序）
var ordered = root.OrderBy(n => n!["id"]!.GetValue<int>()).ToList();
var arr = new JsonArray();
foreach (var n in ordered) arr.Add(n!.DeepClone());

var json = arr.ToJsonString(new JsonSerializerOptions
{
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    WriteIndented = false,
});
File.WriteAllText(ArmorPath, json, new UTF8Encoding(false));

int pieces = arr.Sum(s => s!["pieces"]!.AsArray().Count);
Console.WriteLine($"\narmors.json: 套装 {before} → {arr.Count}，件数 {pieces}，{new FileInfo(ArmorPath).Length:N0} 字节");
