using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TransmogWardrobe;

/// <summary>
/// 经反射访问 Transmog (Fork)。桥接不引用它的程序集，所以它未加载或接口有变化时本 Mod 只是休眠。
/// </summary>
internal static class TransmogApi
{
    internal const string ModId = "rw.mod.transmog";

    internal static Type entryType;
    internal static PropertyInfo entryPawn;
    internal static PropertyInfo entryApparelDef;
    internal static PropertyInfo entryStyleDef;
    internal static PropertyInfo entryColor;
    internal static MethodInfo entryGetApparel;
    private static MethodInfo presetOf;
    internal static PropertyInfo compEnabled;
    internal static PropertyInfo compTransmog;
    internal static MethodInfo compSave;
    internal static MethodInfo compUpdate;
    private static FieldInfo settingsInstance;
    private static FieldInfo ignoreGenderEnabled;
    internal static ConstructorInfo editorCtor;
    private static Type addDialogType;
    private static FieldInfo addDialogPawn;

    public static bool Available { get; private set; }

    public static bool Initialize()
    {
        if (!ModsConfig.IsActive(ModId)) return false;

        try
        {
            ResolveMembers();
            Available = true;
        }
        catch (Exception e)
        {
            Log.Error($"[TransmogWardrobe] Transmog 的接口与预期不一致，本 mod 休眠。{e}");
        }

        return Available;
    }

    private static void ResolveMembers()
    {
        var types = new Dictionary<string, Type>();
        foreach (var name in new[]
                 {
                     "Transmog.Utility", "Transmog.CompTransmog", "Transmog.TransmogMod", "Transmog.Settings",
                     "Transmog.TransmogApparel", "Transmog.Dialog_AddTransmog", "Transmog.Dialog_EditTransmog",
                 })
        {
            types[name] = AccessTools.TypeByName(name);
        }

        var missingTypes = types.Where(pair => pair.Value is null).Select(pair => pair.Key).ToList();
        if (missingTypes.Count > 0) throw new MissingMemberException(string.Join(", ", missingTypes));

        var utility = types["Transmog.Utility"];
        var comp = types["Transmog.CompTransmog"];
        var modClass = types["Transmog.TransmogMod"];
        var settings = types["Transmog.Settings"];
        entryType = types["Transmog.TransmogApparel"];
        addDialogType = types["Transmog.Dialog_AddTransmog"];
        var editor = types["Transmog.Dialog_EditTransmog"];

        presetOf = utility.GetMethod("Preset", [typeof(Pawn)]);
        compEnabled = comp.GetProperty("Enabled");
        compTransmog = comp.GetProperty("Transmog");
        compSave = comp.GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Instance);
        compUpdate = comp.GetMethod("Update");
        settingsInstance = modClass.GetField("settings");
        ignoreGenderEnabled = settings.GetField("IgnoreGenderEnabled");
        entryPawn = entryType.GetProperty("Pawn");
        entryApparelDef = entryType.GetProperty("ApparelDef");
        entryStyleDef = entryType.GetProperty("StyleDef");
        entryColor = entryType.GetProperty("Color");
        entryGetApparel = entryType.GetMethod("GetApparel");
        editorCtor = editor.GetConstructor([entryType]);
        addDialogPawn = addDialogType.GetField("_pawn", BindingFlags.NonPublic | BindingFlags.Instance);

        (string Name, MemberInfo Member)[] required =
        [
            ("Utility.Preset", presetOf),
            ("CompTransmog.Enabled", compEnabled),
            ("CompTransmog.Transmog", compTransmog),
            ("CompTransmog.Update", compUpdate),
            ("TransmogMod.settings", settingsInstance),
            ("Settings.IgnoreGenderEnabled", ignoreGenderEnabled),
            ("TransmogApparel.Pawn", entryPawn),
            ("TransmogApparel.ApparelDef", entryApparelDef),
            ("TransmogApparel.StyleDef", entryStyleDef),
            ("TransmogApparel.Color", entryColor),
            ("TransmogApparel.GetApparel", entryGetApparel),
            ("Dialog_EditTransmog..ctor", editorCtor),
            ("Dialog_AddTransmog._pawn", addDialogPawn),
        ];
        var missing = required.Where(item => item.Member is null).Select(item => item.Name).ToList();
        if (missing.Count > 0) throw new MissingMemberException(string.Join(", ", missing));
    }

    public static bool IgnoreGender => settingsInstance.GetValue(null) is { } settings && ignoreGenderEnabled.GetValue(settings) is true;

    public static TransmogSet GetSet(Pawn pawn)
    {
        if (!Available || pawn is null) return null;

        var comp = presetOf.Invoke(null, [pawn]);
        return comp is null ? null : new TransmogSet(pawn, comp);
    }

    /// <summary>幻化页的「添加」按钮弹出的是 Transmog 自己的窗口，桥接在它入栈时把它换成选择窗口。</summary>
    public static bool TryGetAddDialogPawn(Window window, out Pawn pawn)
    {
        pawn = null;
        if (!Available || window is null || window.GetType() != addDialogType) return false;

        pawn = addDialogPawn.GetValue(window) as Pawn;
        return pawn is not null;
    }
}

/// <summary>一个殖民者当前的幻化集合。对它的修改即时生效；一次会话里的全部修改只压入一层撤销记录。</summary>
internal sealed class TransmogSet
{
    private readonly object comp;
    private readonly Map map;
    private bool sessionStarted;

    internal TransmogSet(Pawn pawn, object comp)
    {
        Pawn = pawn;
        this.comp = comp;
        map = pawn.MapHeld ?? Find.CurrentMap;
    }

    // Transmog 在征召状态下可能切换到另一份列表，所以每次都重新取，不缓存
    private IList Entries => (IList)TransmogApi.compTransmog.GetValue(comp);

    private bool Enabled
    {
        get => (bool)TransmogApi.compEnabled.GetValue(comp);
        set => TransmogApi.compEnabled.SetValue(comp, value);
    }

    internal Pawn Pawn { get; }

    internal int Count => Entries.Count;

    internal ThingDef DefOf(object entry) => TransmogApi.entryApparelDef.GetValue(entry) as ThingDef;

    internal Apparel ApparelOf(object entry) => TransmogApi.entryGetApparel.Invoke(entry, null) as Apparel;

    internal bool Contains(ThingDef def)
    {
        foreach (object entry in Entries)
        {
            if (DefOf(entry) == def) return true;
        }

        return false;
    }

    internal IEnumerable<object> EntrySnapshot()
    {
        foreach (object entry in Entries) yield return entry;
    }

    internal void Toggle(ThingDef def)
    {
        foreach (object entry in Entries)
        {
            if (DefOf(entry) != def) continue;
            Remove(entry);
            return;
        }

        Add(def);
    }

    internal void Remove(object entry)
    {
        BeginSessionChange();
        Entries.Remove(entry);
        Refresh();
    }

    internal void OpenEditor(object entry)
    {
        TransmogApi.entryPawn.SetValue(entry, Pawn);
        Find.WindowStack.Add((Window)TransmogApi.editorCtor.Invoke([entry]));
    }

    private void Add(ThingDef def)
    {
        BeginSessionChange();
        var entry = Activator.CreateInstance(TransmogApi.entryType);
        TransmogApi.entryPawn.SetValue(entry, Pawn);
        TransmogApi.entryApparelDef.SetValue(entry, def);
        var (style, color) = DefaultAppearance(def);
        TransmogApi.entryStyleDef.SetValue(entry, style);
        TransmogApi.entryColor.SetValue(entry, color);
        Entries.Add(entry);
        Refresh();
    }

    private void BeginSessionChange()
    {
        if (sessionStarted) return;

        // CompTransmog.Save 是私有方法，找不到时只是少了撤销记录，不影响功能
        TransmogApi.compSave?.Invoke(comp, null);
        sessionStarted = true;
        // 与 Transmog 的「复制于服装」一致：设置了外观就视为要启用，避免选了却不生效
        if (!Enabled) Enabled = true;
    }

    private void Refresh() => TransmogApi.compUpdate.Invoke(comp, null);

    /// <summary>新条目默认沿用仓库里实物的外观；没有实物时取默认材质的颜色，不能染色则为白色。</summary>
    private (ThingStyleDef Style, Color Color) DefaultAppearance(ThingDef def)
    {
        var sample = map?.listerThings.ThingsOfDef(def).OfType<Apparel>().FirstOrDefault();
        if (sample is not null) return (sample.StyleDef, sample.DrawColor);

        var colorable = def.comps is not null && def.comps.Any(properties => typeof(CompColorable).IsAssignableFrom(properties.compClass));
        var stuff = GenStuff.DefaultStuffFor(def);
        return stuff is not null && colorable ? (null, def.GetColorForStuff(stuff)) : (null, Color.white);
    }
}
