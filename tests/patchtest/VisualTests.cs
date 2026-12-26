// Mode "visuals": the Missing visuals section. #33 the Taunt debuff's icon and marker, #34 Chestplate's material and
// Cardboard Box's closed-box icon. The marker's per-body logic runs on the stand-ins in StandIns.cs and VisualStandIns.cs;
// the Unity work (asset loads, the recolour, the material copy, the icon drawing) needs the game, so the harness checks
// that each part stops cleanly without it and ties every member and asset key it uses to the real DLLs and catalog.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using RoR2;
using ThinkInvisible.TinkersSatchel;
using TinkersSatchelUnofficialPatch;
using UnityEngine;
using Cecil = Mono.Cecil;
using Cil = Mono.Cecil.Cil;

namespace PatchTest
{
    public static partial class Program
    {
        static void Visuals()
        {
            var me = typeof(Program).Assembly;
            var h = new Harmony("patchtest.visuals");
            var updateAll = typeof(CharacterBody).GetMethod(nameof(CharacterBody.UpdateAllTemporaryVisualEffects));
            bool Patched() => Harmony.GetPatchInfo(updateAll)?.Postfixes.Count > 0;

            // ---------- #33 Taunt: before ----------
            var taunt = new BuffDef();
            TauntDebuffModule.tauntDebuff = taunt;
            var body = new CharacterBody();
            body.AddBuff(taunt);
            body.UpdateAllTemporaryVisualEffects();
            Check("taunt: unpatched, a taunted body's effect update adds nothing for Taunt (the problem: no marker)", CharacterBody.Singles.Count == 0 && body.UpdateAlls == 1);
            Check("taunt: unpatched, the debuff keeps TinkersSatchel's icon and white colour", taunt.iconSprite == null && taunt.buffColor == new Color(1f, 1f, 1f, 1f));

            // ---------- #33 Taunt: shapes that aren't there ----------
            TauntVisuals.Patch(h, typeof(string).Assembly, me);
            Check("taunt: a TinkersSatchel without the Taunt module gets one 'not applied' line and nothing is patched",
                CountLogged("Taunt visuals: TinkersSatchel's taunt debuff isn't there or isn't the expected shape (TinkersSatchel changed?), not applied") == 1 && !Patched());
            TauntDebuffModule.tauntDebuff = null;
            TauntVisuals.Patch(h, me, me);
            Check("taunt: the module with no debuff set gets the same line and nothing is patched",
                CountLogged("Taunt visuals: TinkersSatchel's taunt debuff isn't there") == 2 && !Patched());
            TauntDebuffModule.tauntDebuff = taunt;
            Check("taunt: a game without the temporary-effect members is refused for the marker",
                TauntVisuals.Resolve(typeof(string).Assembly, taunt) == "the game's temporary effects aren't the expected shape"
                && !TauntVisuals.Install(h, typeof(string).Assembly, null) && !Patched());
            Check("taunt: the game's members are found on the 1.5.1-shaped body (UpdateAll, the private UpdateSingle with a ref effect, HasBuff(BuffDef), radius)",
                TauntVisuals.Resolve(me, taunt) == null);
            TauntVisuals.Patch(h, me, me);
            Check("taunt: with the game's assets not loadable (as here), one line names both parts and nothing is patched or changed",
                Logged("Taunt visuals: the War Cry icon didn't load, and Merc's Expose effect didn't load (the game changed?), not applied")
                && !Patched() && taunt.iconSprite == null && taunt.buffColor == new Color(1f, 1f, 1f, 1f));

            // ---------- #33 Taunt: the marker, driven by the debuff ----------
            Check("taunt: the marker hook goes in on the game's own per-body effect update", TauntVisuals.Install(h, me, null) && Patched());
            CharacterBody.Singles.Clear();
            var calm = new CharacterBody();
            calm.UpdateAllTemporaryVisualEffects();
            calm.UpdateAllTemporaryVisualEffects();
            Check("taunt: a body that was never taunted costs one buff check and no effect call", CharacterBody.Singles.Count == 0 && calm.UpdateAlls == 2);
            int made = TemporaryVisualEffect.Made;
            body.UpdateAllTemporaryVisualEffects();
            Check("taunt: a taunted body gets the marker through the game's own UpdateSingleTemporaryVisualEffect, at its radius, on its core (no child override)",
                CharacterBody.Singles.SequenceEqual(new[] { "none r=1.5 active=True loc=''" }) && TemporaryVisualEffect.Made == made + 1);
            body.UpdateAllTemporaryVisualEffects();
            Check("taunt: the next update hands the same marker back, so it isn't made twice",
                CharacterBody.Singles.Last() == "had r=1.5 active=True loc=''" && TemporaryVisualEffect.Made == made + 1);
            var big = new CharacterBody { radius = 4f };
            big.AddBuff(taunt);
            big.UpdateAllTemporaryVisualEffects();
            Check("taunt: each body has its own marker, sized by its own radius", CharacterBody.Singles.Last() == "none r=4 active=True loc=''" && TemporaryVisualEffect.Made == made + 2);
            body.RemoveBuff(taunt);
            body.UpdateAllTemporaryVisualEffects();
            Check("taunt: when the debuff ends, the marker is told to go (the game fades it out)", CharacterBody.Singles.Last() == "had r=1.5 active=False loc=''");
            int calls = CharacterBody.Singles.Count;
            body.UpdateAllTemporaryVisualEffects();
            Check("taunt: after that the body is back to no effect call", CharacterBody.Singles.Count == calls);
            body.AddBuff(taunt);
            body.UpdateAllTemporaryVisualEffects();
            Check("taunt: taunted again, it gets a new marker", CharacterBody.Singles.Last() == "none r=1.5 active=True loc=''" && TemporaryVisualEffect.Made == made + 3);
            var other = new BuffDef();
            var marked = new CharacterBody();
            marked.AddBuff(other);
            calls = CharacterBody.Singles.Count;
            marked.UpdateAllTemporaryVisualEffects();
            Check("taunt: another debuff doesn't bring the marker", CharacterBody.Singles.Count == calls);
            CharacterBody.ThrowSingle = true;
            bool ran = NoThrow(() => big.UpdateAllTemporaryVisualEffects()) && NoThrow(() => big.UpdateAllTemporaryVisualEffects());
            CharacterBody.ThrowSingle = false;
            calls = CharacterBody.Singles.Count;
            big.UpdateAllTemporaryVisualEffects();
            Check("taunt: a marker call that throws stops the marker with one line; the game's own update still runs and nothing reaches it",
                ran && CountLogged("Taunt visuals: the marker stopped: stand-in failure (said once)") == 1 && big.UpdateAlls == 4 && CharacterBody.Singles.Count == calls);
            Check("taunt: ring uses warm orange-red tint with capped Cloud Remap boost (no cream/white washout)",
                TauntVisuals.RingR == 1f && TauntVisuals.RingG <= 0.4f && TauntVisuals.RingB <= 0.08f && TauntVisuals.RingBoost <= 1.35f);
            h.UnpatchSelf();

            // ---------- #34 Chestplate ----------
            ChestplateMaterial.Patch(me);
            Check("chestplate: a Chestplate with no item instance gets one 'not applied' line",
                CountLogged("Chestplate material: Chestplate's model isn't there or isn't the expected shape (TinkersSatchel changed?), not applied") == 1);
            ChestplateMaterial.Patch(typeof(string).Assembly);
            Check("chestplate: a TinkersSatchel without Chestplate gets the same line", CountLogged("Chestplate material: Chestplate's model isn't there") == 2);
            var model = ChestplateMaterial.Property(typeof(ModelItem));
            Check("chestplate: modelResource is found on the item's base type (TILER2's CatalogBoilerplate)",
                model?.DeclaringType == typeof(ModelBase) && model.PropertyType == typeof(GameObject));

            // ---------- #34 Cardboard Box ----------
            PackBox.instance = null;
            PackBoxClosedIcon.Patch(me);
            Check("packbox: no Cardboard Box instance gets one 'not applied' line",
                CountLogged("Cardboard Box icon: TinkersSatchel's closed-box icon isn't there or isn't the expected shape (TinkersSatchel changed?), not applied") == 1);
            PackBox.instance = new PackBox();
            PackBoxClosedIcon.Patch(me);
            Check("packbox: a Cardboard Box whose closed-box sprite isn't loaded gets the same line", CountLogged("Cardboard Box icon: TinkersSatchel's closed-box icon isn't there") == 2);
            PackBoxClosedIcon.Patch(typeof(string).Assembly);
            Check("packbox: a TinkersSatchel without Cardboard Box gets the same line", CountLogged("Cardboard Box icon: TinkersSatchel's closed-box icon isn't there") == 3);
            Check("packbox: nothing was drawn, so the slot keeps TinkersSatchel's own closed box", PackBoxClosedIcon.Shown is null);
            Check("packbox: an opaque box pixel covers the background", PackBoxClosedIcon.Over(new Color32(10, 20, 30, 255), new Color32(200, 100, 50, 255)).Equals(new Color32(10, 20, 30, 255)));
            Check("packbox: a clear box pixel shows the background", PackBoxClosedIcon.Over(new Color32(10, 20, 30, 0), new Color32(200, 100, 50, 255)).Equals(new Color32(200, 100, 50, 255)));
            Check("packbox: a half-clear box pixel (the outline's glow) mixes half and half over an opaque background",
                PackBoxClosedIcon.Over(new Color32(255, 0, 0, 128), new Color32(0, 0, 255, 255)).Equals(new Color32(128, 0, 127, 255)));
            Check("packbox: over a clear background (an icon's corners) the box pixel stays as it is",
                PackBoxClosedIcon.Over(new Color32(255, 0, 0, 128), new Color32(0, 0, 255, 0)).Equals(new Color32(255, 0, 0, 128)));
            Check("packbox: both clear stays clear", PackBoxClosedIcon.Over(new Color32(9, 9, 9, 0), new Color32(9, 9, 9, 0)).Equals(new Color32(0, 0, 0, 0)));
            var ours = ReadDll(typeof(PackBoxClosedIcon).Assembly.Location);
            var slot = ours.GetType("TinkersSatchelUnofficialPatch.RemovedHooks").Methods.First(x => x.Name == "EquipmentIconPostfix");
            Check("packbox: the Cardboard Box replacement shows the drawing when there is one, else TinkersSatchel's own closed box",
                Body(slot).Any(i => i.OpCode.Code == Cil.Code.Ldsfld && ((Cecil.FieldReference)i.Operand).Name == "Shown"
                    && ((Cecil.FieldReference)i.Operand).DeclaringType.Name == "PackBoxClosedIcon"));
            Check("packbox: the drawing doesn't write TinkersSatchel's closed-box field (no reflection writes), so the boxed ally's card keeps its picture",
                !ours.GetType("TinkersSatchelUnofficialPatch.PackBoxClosedIcon").Methods.SelectMany(Body).Any(i => i.Operand is Cecil.MethodReference r && (r.Name == "SetValue" || r.Name == "Set")));
            var recolour = Method(ours.GetType("TinkersSatchelUnofficialPatch.TauntVisuals"), "Recolour");
            Check("taunt: Recolour keeps _RemapTex intact (no square) and caps _Boost",
                !Body(recolour).Any(i => i.OpCode.Code == Cil.Code.Ldstr && (string)i.Operand == "_RemapTex")
                && Body(recolour).Any(i => i.OpCode.Code == Cil.Code.Ldstr && (string)i.Operand == "_Boost"));

            VisualsReal();
        }

        static void VisualsReal()
        {
            Real("visuals real: TinkersSatchel", Plugin("TinkersSatchel.dll"), m =>
            {
                var module = m.GetType(TauntVisuals.ModuleType);
                Check("taunt real: TauntDebuffModule.tauntDebuff is a public static BuffDef field",
                    module?.Fields.Any(f => f.Name == TauntVisuals.BuffField && f.IsStatic && f.IsPublic && f.FieldType.FullName == "RoR2.BuffDef") == true);
                var setup = Method(module, "SetupAttributes");
                Check("taunt real: it gets the game's crossed-swords icon and a white colour (what the patch replaces)",
                    Body(setup).Any(i => i.OpCode.Code == Cil.Code.Ldstr && (string)i.Operand == "RoR2/Base/Common/MiscIcons/texAttackIcon.png")
                    && Body(setup).Any(i => i.OpCode.Code == Cil.Code.Stfld && ((Cecil.FieldReference)i.Operand).Name == "iconSprite")
                    && Body(setup).Any(i => i.OpCode.Code == Cil.Code.Stfld && ((Cecil.FieldReference)i.Operand).Name == "buffColor"));
                Check("taunt real: the taunt is shown only as that buff count (TauntDebuffController sets it with SetBuffCount), so the debuff is what each PC sees",
                    m.GetType("ThinkInvisible.TinkersSatchel.TauntDebuffController")?.Methods.Any(x => Calls(x).Any(c => c.Name == "SetBuffCount")) == true);
                Check("taunt real: TinkersSatchel adds no marker of its own (no temporary effect anywhere in the module)",
                    AllTypes(m).Where(t => t.Name.StartsWith("TauntDebuff")).SelectMany(t => t.Methods).All(x => !Calls(x).Any(c => c.Name.Contains("TemporaryVisualEffect"))));

                var gear = m.GetType(ChestplateMaterial.ItemType);
                var gearSetup = Method(gear, "SetupAttributes");
                var gearStrings = Body(gearSetup).Where(i => i.OpCode.Code == Cil.Code.Ldstr).Select(i => (string)i.Operand).ToList();
                Check("chestplate real: Chestplate puts the game's matChest1 on its GoldenGear2 part's MeshRenderer",
                    gearStrings.Contains(ChestplateMaterial.Part) && gearStrings.Contains("RoR2/Base/Chest1/matChest1.mat") && Calls(gearSetup).Any(c => c.Name == "set_material"));
                Cecil.TypeDefinition Up(Cecil.TypeReference r) => r?.Resolve();
                Cecil.PropertyDefinition model = null;
                for (var t = gear; t != null && model == null; t = Up(t.BaseType)) model = t.Properties.FirstOrDefault(p => p.Name == ChestplateMaterial.ModelProperty);
                Check("chestplate real: modelResource is a GameObject property on its base type", model?.PropertyType.FullName == "UnityEngine.GameObject" && model.DeclaringType != gear);
                Check("chestplate real: Chestplate has no item displays (nothing in it reads idrPrefab or builds display rules), so the pickup model is the one to change",
                    gear?.Methods.All(x => Body(x).All(i => !(i.Operand is Cecil.MemberReference r) || !(r.Name.Contains("idrPrefab") || r.Name.Contains("DisplayRule") || r.DeclaringType?.Name?.Contains("DisplayRule") == true))) == true);

                var box = m.GetType(PackBoxClosedIcon.ItemType);
                Check("packbox real: secondaryIconResource is a readonly Sprite field (read, never written, by this patch)",
                    box?.Fields.Any(f => f.Name == PackBoxClosedIcon.Field && f.IsInitOnly && !f.IsStatic && f.FieldType.FullName == "UnityEngine.Sprite") == true);
                Cecil.PropertyDefinition open = null;
                for (var t = box; t != null && open == null; t = Up(t.BaseType)) open = t.Properties.FirstOrDefault(p => p.Name == PackBoxClosedIcon.OpenProperty);
                Check("packbox real: the open-box icon is the iconResource Sprite property on its base type", open?.PropertyType.FullName == "UnityEngine.Sprite");
                Check("packbox real: the closed box is TinkersSatchel's packBoxIconClosed.png; its ally card reads the field, which stays as it is",
                    box?.Methods.SelectMany(Body).Any(i => i.OpCode.Code == Cil.Code.Ldstr && ((string)i.Operand).EndsWith("/packBoxIconClosed.png")) == true
                    && Body(Method(box, "AllyCardController_UpdateInfo")).Any(i => i.OpCode.Code == Cil.Code.Ldfld && ((Cecil.FieldReference)i.Operand).Name == PackBoxClosedIcon.Field));
            });

            Real("visuals real: the game's members", GameDll("RoR2.dll"), gm =>
            {
                var buffDef = gm.GetType("RoR2.BuffDef");
                Check("taunt real: BuffDef.iconSprite is a Sprite field and buffColor a Color field",
                    buffDef?.Fields.Any(f => f.Name == "iconSprite" && !f.IsStatic && f.FieldType.FullName == "UnityEngine.Sprite") == true
                    && buffDef.Fields.Any(f => f.Name == "buffColor" && !f.IsStatic && f.FieldType.FullName == "UnityEngine.Color"));
                bool Sets(Cecil.MethodDefinition x, string member) => Body(x).Any(i => (i.OpCode.Code == Cil.Code.Stfld && ((Cecil.FieldReference)i.Operand).Name == member)
                    || ((i.OpCode.Code == Cil.Code.Call || i.OpCode.Code == Cil.Code.Callvirt) && ((Cecil.MethodReference)i.Operand).Name == "set_" + member));
                var cb = gm.GetType("RoR2.CharacterBody");
                var all = Method(cb, "UpdateAllTemporaryVisualEffects");
                Check("taunt real: UpdateAllTemporaryVisualEffects is a public instance method with no parameters", all != null && all.IsPublic && !all.IsStatic && all.Parameters.Count == 0);
                var single = cb?.Methods.FirstOrDefault(x => x.Name == "UpdateSingleTemporaryVisualEffect" && x.Parameters.Count == 5 && x.Parameters[1].ParameterType.FullName == "UnityEngine.GameObject");
                Check("taunt real: UpdateSingleTemporaryVisualEffect(ref TemporaryVisualEffect, GameObject, float, bool, string) is there",
                    single != null && Params(single) == "RoR2.TemporaryVisualEffect&,UnityEngine.GameObject,System.Single,System.Boolean,System.String");
                Check("taunt real: the game shows Merc's Expose the same way (UpdateAll hands its prefab to UpdateSingle while the body has the buff)",
                    Body(all).Any(i => i.OpCode.Code == Cil.Code.Ldsfld && ((Cecil.FieldReference)i.Operand).Name == "mercExposeEffectPrefab")
                    && Calls(all).Count(c => c.Name == "UpdateSingleTemporaryVisualEffect") > 20 && Calls(all).Any(c => c.Name == "HasBuff"));
                Check("taunt real: UpdateSingle makes the effect from the prefab with the body's radius, and tells it to exit when it turns off",
                    Calls(single).Any(c => c.Name == "Instantiate") && Sets(single, "radius") && Sets(single, "visualState"));
                Check("taunt real: each body runs it at the end of RecalculateStats, on every PC", Calls(Method(cb, "RecalculateStats")).Any(c => c.Name == "UpdateAllTemporaryVisualEffects"));
                Check("taunt real: radius is a public float property and HasBuff(BuffDef) a public method",
                    cb?.Properties.Any(p => p.Name == "radius" && p.GetMethod?.IsPublic == true && p.PropertyType.FullName == "System.Single") == true
                    && cb.Methods.Any(x => x.Name == "HasBuff" && x.IsPublic && Params(x) == "RoR2.BuffDef"));
            });

            Real("visuals real: Unity's drawing members", GameDll("UnityEngine.CoreModule.dll"), um =>
            {
                Cecil.TypeDefinition T(string n) => um.GetType(n);
                bool Has(string type, string name, string ps) => T(type)?.Methods.Any(x => x.Name == name && Params(x) == ps) == true;
                Check("packbox real: Graphics.Blit(Texture, RenderTexture, Vector2, Vector2) and RenderTexture.GetTemporary(w, h, depth, format, readWrite)",
                    Has("UnityEngine.Graphics", "Blit", "UnityEngine.Texture,UnityEngine.RenderTexture,UnityEngine.Vector2,UnityEngine.Vector2")
                    && Has("UnityEngine.RenderTexture", "GetTemporary", "System.Int32,System.Int32,System.Int32,UnityEngine.RenderTextureFormat,UnityEngine.RenderTextureReadWrite"));
                Check("packbox real: Texture2D.ReadPixels(Rect, int, int), GetPixels32(), SetPixels32(Color32[]) and Apply(bool, bool)",
                    Has("UnityEngine.Texture2D", "ReadPixels", "UnityEngine.Rect,System.Int32,System.Int32") && Has("UnityEngine.Texture2D", "GetPixels32", "")
                    && Has("UnityEngine.Texture2D", "SetPixels32", "UnityEngine.Color32[]") && Has("UnityEngine.Texture2D", "Apply", "System.Boolean,System.Boolean"));
                Check("packbox real: Sprite.Create(Texture2D, Rect, Vector2, float) and Sprite.textureRect",
                    Has("UnityEngine.Sprite", "Create", "UnityEngine.Texture2D,UnityEngine.Rect,UnityEngine.Vector2,System.Single")
                    && T("UnityEngine.Sprite")?.Properties.Any(p => p.Name == "textureRect") == true);
                Check("chestplate real: Material.DisableKeyword(string) and SetFloat(string, float); Renderer.sharedMaterials",
                    Has("UnityEngine.Material", "DisableKeyword", "System.String") && Has("UnityEngine.Material", "SetFloat", "System.String,System.Single")
                    && T("UnityEngine.Renderer")?.Properties.Any(p => p.Name == "sharedMaterials") == true);
            });

            var catalog = managed == null ? null : Path.GetFullPath(Path.Combine(managed, @"..\StreamingAssets\aa\catalog.json"));
            if (catalog == null || !File.Exists(catalog)) Skip("visuals real: the game's asset catalog: file not found");
            else
            {
                var text = File.ReadAllText(catalog);
                var keyData = Regex.Match(text, "\"m_KeyDataString\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
                var keys = keyData.Length == 0 ? "" : Encoding.ASCII.GetString(Convert.FromBase64String(keyData));
                var wanted = new[] { TauntVisuals.IconKey, TauntVisuals.MarkerKey, PackBoxClosedIcon.Background, "RoR2/Base/Chest1/matChest1.mat" };
                var missing = wanted.Where(k => !keys.Contains(k)).ToList();
                foreach (var k in missing) Console.WriteLine("      not an Addressables key: " + k);
                Check("visuals real: the War Cry icon, Merc's Expose effect, the equipment background and matChest1 are Addressables keys in the game's catalog", keys.Length > 0 && missing.Count == 0);
            }
        }
    }
}
