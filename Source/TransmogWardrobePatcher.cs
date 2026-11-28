using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TransmogWardrobe;

/// <summary>
/// 入口。先解析 Transmog 的接口，再挂两类补丁：把幻化页「添加」按钮弹出的窗口换成选择窗口，
/// 以及让选择窗口的预览显示幻化服装。两个渲染补丁各自捕获异常，预览失效时不影响窗口的打开。
/// </summary>
[StaticConstructorOnStartup]
public static class TransmogWardrobePatcher
{
    static TransmogWardrobePatcher()
    {
        if (!TransmogApi.Initialize())
        {
            if (!ModsConfig.IsActive(TransmogApi.ModId))
                Log.Message("[TransmogWardrobe] Transmog 未启用，本 mod 休眠。");
            return;
        }

        var harmony = new Harmony("codexvn.TransmogWardrobe");
        harmony.Patch(AccessTools.Method(typeof(WindowStack), nameof(WindowStack.Add), [typeof(Window)]),
            postfix: new HarmonyMethod(typeof(TransmogWardrobePatcher), nameof(Postfix_WindowAdded)));

        var getDynamicNodes = AccessTools.FindIncludingInnerTypes(typeof(DynamicPawnRenderNodeSetup_Apparel), type =>
            !type.Name.Contains("<GetDynamicNodes>")
                ? null
                : type.GetDeclaredMethods().FirstOrDefault(method => method.Name.Contains("MoveNext")));
        PatchPreviewSubstitution(harmony, getDynamicNodes);
        PatchPreviewSubstitution(harmony, AccessTools.Method(typeof(PawnRenderTree), "AdjustParms"));
        Log.Message("[TransmogWardrobe] 已加载。");
    }

    /// <summary>幻化页的「添加」按钮仍然弹出 Transmog 自己的窗口，在它入栈时换成选择窗口。</summary>
    public static void Postfix_WindowAdded(Window window)
    {
        if (!TransmogApi.TryGetAddDialogPawn(window, out var pawn)) return;

        Dialog_TransmogWardrobe picker = null;
        try
        {
            var set = TransmogApi.GetSet(pawn);
            if (set is not null) picker = new Dialog_TransmogWardrobe(pawn, set);
        }
        catch (Exception e)
        {
            Log.Error($"[TransmogWardrobe] 打开选择窗口失败，改用 Transmog 自带的窗口。{e}");
        }

        if (picker is null) return;

        Find.WindowStack.TryRemove(window, false);
        // 同一时间只保留一个选择窗口
        if (Find.WindowStack.WindowOfType<Dialog_TransmogWardrobe>() is null) Find.WindowStack.Add(picker);
    }

    private static void PatchPreviewSubstitution(Harmony harmony, MethodBase original)
    {
        if (original is null)
        {
            Log.Warning("[TransmogWardrobe] 未找到预览用的渲染方法，预览不会显示幻化服装。");
            return;
        }

        try
        {
            harmony.Patch(original, transpiler: new HarmonyMethod(typeof(TransmogWardrobePatcher), nameof(Transpiler_UsePreviewApparel)));
        }
        catch (Exception e)
        {
            Log.Error($"[TransmogWardrobe] 给 {original.DeclaringType?.Name}.{original.Name} 打补丁失败，预览不会显示幻化服装。{e}");
        }
    }

    // 选择窗口请求预览肖像时，把渲染流程里枚举的服装列表换成窗口提供的幻化条目。
    // 指令序列移植自 Choose Your Outfit 的同类补丁：栈上原有一个服装列表，命中时先把它弹出，再压入预览列表，保证栈平衡
    public static IEnumerable<CodeInstruction> Transpiler_UsePreviewApparel(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        return new CodeMatcher(instructions, generator)
            .MatchStartForward(CodeMatch.Calls(AccessTools.Method(typeof(List<Apparel>), nameof(List<>.GetEnumerator))))
            .CreateLabel(out var label)
            .DeclareLocal(typeof(Dialog_TransmogWardrobe), out var window)
            .Insert(
                CodeInstruction.Call(typeof(Dialog_TransmogWardrobe), nameof(Dialog_TransmogWardrobe.PreviewSource)),
                new CodeInstruction(OpCodes.Stloc_S, window),
                new CodeInstruction(OpCodes.Ldloc_S, window),
                new CodeInstruction(OpCodes.Brfalse_S, label),
                new CodeInstruction(OpCodes.Pop),
                new CodeInstruction(OpCodes.Ldloc_S, window),
                CodeInstruction.LoadField(typeof(Dialog_TransmogWardrobe), nameof(Dialog_TransmogWardrobe.preApparelsApparel)))
            .InstructionEnumeration();
    }
}
