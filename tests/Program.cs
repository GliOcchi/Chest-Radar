using ChestRadar;
using Mono.Cecil;
using Mono.Cecil.Cil;
int assertions = 0;
void Check(bool condition, string message) { assertions++; if (!condition) throw new Exception(message); }
var cache = new LabelTextCache();
// Explicit output fixtures for every combination of displayed name, cost and distance.
var fixtures = new (string name, int cost, bool distance, int metres, string expected)[] {
    ("", 0, false, 0, ""), ("Chest", 0, false, 0, "Chest"),
    ("", 25, false, 0, "$25"), ("Chest", 25, false, 0, "Chest $25"),
    ("", 0, true, 8, "8m"), ("Chest", 0, true, 8, "Chest 8m"),
    ("", 25, true, 8, "$25 8m"), ("Chest", 25, true, 8, "Chest $25 8m"),
    ("Chest", 35, true, 8, "Chest $35 8m"), ("Chest", 35, true, 9, "Chest $35 9m"),
    ("Baú", 35, true, 9, "Baú $35 9m"), ("Baú", 0, true, 9, "Baú 9m"),
    ("Baú", 0, false, 100, "Baú"), ("", 0, true, 0, "0m")
};
foreach (var f in fixtures) {
    var text = cache.Get(f.name, f.cost, f.distance, f.metres);
    Check(text == f.expected, "Incorrect text: " + text);
    Check(ReferenceEquals(text, cache.Get(f.name, f.cost, f.distance, f.metres)), "Unchanged text was rebuilt");
}
cache.Get("Chest", 25, false, 1);
var stable = cache.Get("Chest", 25, false, 2);
Check(ReferenceEquals(stable, cache.Get("Chest", 25, false, 999)), "Hidden distance invalidates text");
// Resolve the compiled mod's game/Unity/BepInEx member references against this installation.
var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(args[3]);
resolver.AddSearchDirectory(args[4]);
using var mod = AssemblyDefinition.ReadAssembly(args[0], new ReaderParameters { AssemblyResolver = resolver });
using var original = AssemblyDefinition.ReadAssembly(args[1]);
IEnumerable<TypeDefinition> Types(IEnumerable<TypeDefinition> roots) { foreach(var t in roots) { yield return t; foreach(var nested in Types(t.NestedTypes)) yield return nested; } }
var calls = Types(mod.MainModule.Types).SelectMany(t=>t.Methods).Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>().ToArray();
var originalCalls = Types(original.MainModule.Types).SelectMany(t=>t.Methods).Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>().ToArray();
Check(originalCalls.Count(m=>m.Name == "FindObjectsOfType") == 3, "Unexpected baseline");
Check(calls.All(m=>m.Name != "FindObjectsOfType"), "Global object search remains");
Check(calls.Count(m=>m.Name == "GetInstancesList") == 3, "Missing instance registry");
int resolved=0;
foreach(var m in calls) {
    var scope = m.DeclaringType.Scope.Name;
    if(scope is "RoR2" or "BepInEx" or "LegacyResourcesAPI" || scope.StartsWith("UnityEngine")) {
        Check(m.Resolve() != null, "Missing API: " + m.FullName); resolved++;
    }
}
var plugin = mod.MainModule.GetType("ChestRadar.ChestRadarPlugin");
var info = plugin.CustomAttributes.Single(a=>a.AttributeType.Name == "BepInPlugin");
Check((string)info.ConstructorArguments[0].Value == "ivan.ChestRadar", "GUID changed");
Check((string)info.ConstructorArguments[2].Value == "1.3.3", "Version incorrect");
var source = File.ReadAllText(args[2]);
var originalPlugin = original.MainModule.GetType("ChestRadar.ChestRadarPlugin");
string[] ConfigConstants(TypeDefinition type, string method) => type.Methods.Single(m=>m.Name == method).Body.Instructions
    .Where(i=>i.OpCode == OpCodes.Ldstr || i.OpCode.Code.ToString().StartsWith("Ldc_"))
    .Select(i=>i.OpCode.Code + ":" + i.Operand).ToArray();
Check(ConfigConstants(plugin, "Awake").Take(ConfigConstants(originalPlugin, "Awake").Length).SequenceEqual(ConfigConstants(originalPlugin, "Awake")), "Config keys/defaults/colors/descriptions changed");
Check(ConfigConstants(plugin, "BindCategory").SequenceEqual(ConfigConstants(originalPlugin, "BindCategory")), "Category config changed");
Check(source.Contains("Stage.onStageStartGlobal -= OnStageStart"), "Stage event leaks");
// Optional Quality recognition: absent table, unrelated table, real namespace, derived table.
Check(!QualityChestDetection.IsQualityDropTable(null), "Null table classified as Quality");
Check(!QualityChestDetection.IsQualityDropTable(new object()), "Normal table classified as Quality");
Check(!QualityChestDetection.IsQualityDropTable(new Other.QualityPickupDropTable()), "Same short name misclassified");
Check(QualityChestDetection.IsQualityDropTable(new ItemQualities.QualityPickupDropTable()), "Quality table not recognized");
Check(QualityChestDetection.IsQualityDropTable(new DerivedTable()), "Derived Quality table not recognized");
var qcache = new LabelTextCache();
Check(qcache.Get("Chest", 25, true, 8, true) == "Chest [Quality] $25 8m", "Quality label incorrect");
var qtext = qcache.Get("Chest", 25, true, 8, true);
Check(ReferenceEquals(qtext, qcache.Get("Chest", 25, true, 8, true)), "Quality text rebuilt");
Check(qcache.Get("Chest", 25, true, 8, false) == "Chest $25 8m", "Quality state change not reflected");
Check(qcache.Get("Large Chest", 0, false, 0, true) == "Large Chest [Quality]", "Chest subtype lost");
// Regression fixtures from the reported screenshot, plus nested tags and cache invalidation.
var fixedText = new LabelTextCache();
Check(fixedText.Get("Shrine of Blood (+<style=cShrine>$582</style>)", 0, true, 421) == "Shrine of Blood (+$582) 421m", "Shrine formatting tags leaked");
Check(fixedText.Get("Chest - Quality", 50, true, 22, true) == "Chest - Quality $50 22m", "Quality duplicated");
Check(fixedText.Get("Chest - <color=#33FFFF>Quality</color>", 50, true, 22, true) == "Chest - Quality $50 22m", "Styled Quality duplicated");
Check(fixedText.Get("Quality Chest", 0, false, 0, true) == "Quality Chest", "Prefix Quality duplicated");
Check(fixedText.Get("Chest [QUALITY]", 0, false, 0, true) == "Chest [QUALITY]", "Case-insensitive Quality duplicated");
Check(fixedText.Get("<style=cShrine><color=#fff>Shrine</color></style>", 0, false, 0) == "Shrine", "Nested tags leaked");
Check(fixedText.Get("Chest < 2", 0, false, 0) == "Chest < 2", "Literal angle bracket removed");
Check(fixedText.Get("Chest <style", 0, false, 0) == "Chest <style", "Incomplete text removed");
Check(fixedText.Get("Qualityless Chest", 0, false, 0, true) == "Qualityless Chest [Quality]", "Partial word counted as Quality");
Check(fixedText.Get("<color=red>Large Chest</color>", 25, true, 10, true) == "Large Chest [Quality] $25 10m", "Subtype or suffix lost");
var cachedFixed = fixedText.Get("<color=red>Large Chest</color>", 25, true, 10, true);
Check(ReferenceEquals(cachedFixed, fixedText.Get("<color=red>Large Chest</color>", 25, true, 10, true)), "Sanitized text rebuilt");
Check(fixedText.Get("<color=red>Large Chest</color>", 30, true, 11, true) == "Large Chest [Quality] $30 11m", "Price/distance change lost");
Check(fixedText.Get("<color=red>Large Chest</color>", 30, true, 11, false) == "Large Chest $30 11m", "Quality state cache stale");
Check(fixedText.Get("", 0, true, 8, false) == "8m", "Hidden name regression");
Check(!mod.MainModule.AssemblyReferences.Any(a=>a.Name == "ItemQualities"), "Quality became a hard dependency");
using var quality = AssemblyDefinition.ReadAssembly(args[5], new ReaderParameters { AssemblyResolver = resolver });
Check(quality.MainModule.GetType("ItemQualities.QualityPickupDropTable")?.BaseType.FullName == "RoR2.PickupDropTable", "Installed Quality integration contract changed");
Check(calls.Any(c=>c.Name == "set_color" && c.DeclaringType.FullName == "UnityEngine.SpriteRenderer"), "Native icons not tinted");
Console.WriteLine($"PASS: {assertions} checks; {resolved} installed API calls resolved; original config preserved; optional Quality recognition, label cache and no hard dependency verified.");

class DerivedTable : ItemQualities.QualityPickupDropTable { }
namespace ItemQualities { class QualityPickupDropTable { } }
namespace Other { class QualityPickupDropTable { } }
