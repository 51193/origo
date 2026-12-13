using System;
using System.Collections.Generic;
using Godot;
using Origo.Match3Demo.Logic;

namespace Origo.Match3Demo;

/// <summary>
///     Bilingual (Simplified Chinese / English) localization catalog for the 3D
///     Match-3 Roguelike demo. Language selection persists across saves via Origo's
///     <c>SystemBlackboard</c>.
/// </summary>
public static class Match3Loc
{
    public const string LangZh = "zh";
    public const string LangEn = "en";

    private static readonly Dictionary<string, (string Zh, string En)> _ui = new(StringComparer.Ordinal)
    {
        ["title"] = ("ORIGO 3D 血月猎魔三消", "ORIGO 3D BLOOD MOON MATCH-3"),
        ["subtitle"] = ("吸血鬼猎人 × 海克斯三选一 × 古堡防线肉鸽", "Vampire Hunter × Hextech Augments × Gothic Roguelike"),
        ["menu.start"] = ("开始新冒险", "Start New Run"),
        ["menu.continue"] = ("继续上次进度", "Continue Last Run"),
        ["menu.load"] = ("读取存档", "Load Save"),
        ["menu.resume"] = ("返回游戏", "Resume Run"),
        ["menu.quit"] = ("退出游戏", "Quit Game"),
        ["menu.lang"] = ("语言：简体中文 (切换 English)", "Language: English (Switch 中文)"),
        ["menu.back"] = ("返回主菜单", "Back"),
        ["hud.score"] = ("得分", "SCORE"),
        ["hud.combo"] = ("连击", "COMBO"),
        ["hud.wave"] = ("波次", "WAVE"),
        ["hud.kills"] = ("击杀", "KILLS"),
        ["hud.augments"] = ("强化", "AUGMENTS"),
        ["hud.next"] = ("下次三选一", "Next"),
        ["hud.new_run"] = ("新局", "New Run"),
        ["hud.auto_save"] = ("快速存档", "Auto Save"),
        ["hud.menu"] = ("主菜单", "Menu"),
        ["hud.save"] = ("存档", "Save"),
        ["hud.load"] = ("读档", "Load"),
        ["hud.del"] = ("删", "Del"),
        ["hud.empty"] = ("(空)", "(empty)"),
        ["hud.skills_hint"] = ("主动技能 (Q/W/E)：通过海克斯强化解锁", "Active Skills (Q/W/E): Unlock via Augments"),
        ["hud.ready"] = ("就绪", "READY"),
        ["hud.aiming"] = ("瞄准中...", "AIMING..."),
        ["hud.aim_banner"] = ("正在瞄准 [{0}]：点击棋盘任意宝石释放（右键 / Esc 取消）", "AIMING [{0}]: Click any gem on the board (Right-Click / Esc to cancel)"),
        ["draft.header"] = ("海克斯强化 · 三选一", "CHOOSE AN AUGMENT"),
        ["draft.select"] = ("选择强化", "SELECT"),
        ["draft.reroll"] = ("刷新选项 (剩余 {0} 次)", "Reroll Choices ({0} left)"),
        ["rarity.silver"] = ("白银", "SILVER"),
        ["rarity.gold"] = ("黄金", "GOLD"),
        ["rarity.prismatic"] = ("棱彩", "PRISMATIC"),
        ["gameover.title"] = ("圣坛失守", "FALLEN TO THE NIGHT"),
        ["gameover.sub"] = ("血族军团突破了猎人的银质结界！", "The Blood Moon legion breached your silver ward!"),
        ["gameover.summary"] = ("得分：{0}  •  击杀：{1}\n波次：{2}  •  强化：{3}  •  最高连击：x{4}", "Score: {0}  •  Kills: {1}\nWave: {2}  •  Augments: {3}  •  Best Combo: x{4}"),
        ["gameover.retry"] = ("再来一局", "Try Again"),
        ["gameover.load"] = ("读取最近存档", "Load Last Save"),
        ["hud.boss"] = ("【首领降临】", "[BOSS]"),
        ["hud.endless"] = ("无尽", "ENDLESS"),
        ["victory.title"] = ("黎明破晓 · 通关胜利！", "DAWN BREAKS — VICTORY!"),
        ["victory.sub"] = ("你击败了血月大领主，守护了圣坛！（已完成全部 15 波）", "You vanquished the Blood Moon Lord and cleared all 15 waves!"),
        ["victory.endless"] = ("进入血月无尽模式", "Enter Endless Mode"),
        ["victory.replay"] = ("再来一局", "Play Again")
    };

    private static readonly Dictionary<string, (string NameZh, string DescZh, string? BadgeZh)> _augmentsZh = new(StringComparer.Ordinal)
    {
        ["sharp_blade"] = ("锐利魔刃", "所有三消攻击的基础伤害提升 +25%。（最多叠加 3 次）", null),
        ["combo_mastery_1"] = ("连击精通 I", "每次连锁反应（Combo ≥ 2）额外提供 +22% 伤害。解锁【连击链】。", "连击 I"),
        ["bomb_mastery_1"] = ("爆破专精 I", "特殊砖块（射线、炸弹、彩球）造成的伤害提升 +35%。解锁【爆破链】。", "爆破 I"),
        ["frost_aura_1"] = ("寒霜光环 I", "所有逼近的敌人移动速度永久降低 18%。解锁【控场链】。", "控场 I"),
        ["lucky_crit"] = ("奥术精准 I", "每次攻击有 20% 概率暴击，造成 1.65× 伤害。解锁【暴击链】。", "暴击 I"),
        ["swift_board"] = ("迅捷落子 I", "交换、消除与下落动画速度加快 22%。解锁【节奏链】。", "节奏 I"),
        ["cd_haste"] = ("海克斯急速", "所有主动技能的冷却时间缩短 22%。（最多叠加 2 次）", null),
        ["heavy_knockback"] = ("重击震退 II", "单次伤害 ≥ 75 时，将最前方的敌人击退 0.85 格。", "控场 II"),
        ["color_red_fury"] = ("红宝石狂热", "消除红宝石时，本次攻击伤害额外提升 +45%！", null),
        ["color_blue_charge"] = ("蓝宝石导能", "每消除 1 颗蓝宝石，所有主动技能冷却缩短 0.35 秒。", null),
        ["bomb_2x2"] = ("方块爆破 II", "任意 2×2 同色方块也能直接合成 3×3 炸弹！解锁【巨型炸弹】。", "爆破 II"),
        ["combo_frost_nova"] = ("寒冰连锁 II", "达成 Combo ≥ 3 时冻结全场敌人 1.8 秒！解锁【时间膨胀】。", "连击 II"),
        ["natural_special_1"] = ("天降奇兵 I", "重力补落的新宝石有 5.5% 概率天生为特殊砖块。解锁【棱镜链】。", "棱镜 I"),
        ["dual_cross_line"] = ("双生十字射线 II", "横消与竖消射线升级为同时清除整行 + 整列的十字激光！", "棱镜 II"),
        ["crit_overload"] = ("暴击过载 II", "暴击率额外 +18%，且暴击倍率提升至 2.15×！", "暴击 II"),
        ["color_reduce_4"] = ("色彩精简", "棋盘宝石颜色从 5 色减少至 4 色，大幅提升连消与特殊块产出！", null),
        ["greedy_overflow"] = ("贪婪溢伤", "击杀敌人后穿透到下一名敌人的溢出伤害额外放大 +35%！", null),
        ["last_stand"] = ("绝境反击", "每局限 1 次：敌人首次触碰主角时不致死，而是将全体敌人震退回半场！", null),
        ["color_green_convert"] = ("翡翠共振", "消除绿翡翠时，随机将场上 1 颗普通宝石染成数量最多的颜色。", null),
        ["overkill_detonate"] = ("过载收割", "每击杀 1 名敌人，自动在棋盘上随机锻造 1 颗射线特殊砖块！", null),
        ["active_pinpoint_bomb"] = ("【主动】定点爆破", "点击棋盘任意宝石，立刻引爆 3×3（巨型核芯为 5×5）范围！冷却 10 秒", null),
        ["active_shockwave"] = ("【主动】斥力冲击波", "立刻将所有敌人击退 3.5 格并短暂冻结！冷却 14 秒", "控场 II"),
        ["board_expand_9"] = ("巨型棋盘 I (9×9)", "棋盘实时扩展至 9×9，解锁更高连击与特殊块！解锁【10×10】。", "棋盘 I"),
        ["board_expand_10"] = ("超级棋盘 II (10×10)", "棋盘实时扩展至 10×10 超大宝石矩阵！", "棋盘 II"),
        ["bomb_mega_5x5"] = ("热核爆破 III", "所有炸弹范围扩大为 5×5 巨型爆破，且特殊块伤害额外 +35%！", "爆破 III"),
        ["combo_time_dilation"] = ("时空连锁 III", "棋盘处于消除或下落动画期间，右侧敌人时间完全静止！", "连击 III"),
        ["alchemy_color_bomb"] = ("炼金棱镜 III", "彩虹炸弹消除目标颜色时，每颗同色宝石都会触发 3×3 连环爆破！", "棱镜 III"),
        ["free_swap"] = ("自由换位 II", "允许任意相邻两格自由换位，即使未构成三消也不会回弹！", "节奏 II"),
        ["color_bomb_factory"] = ("彩球工厂", "每完成 5 次有效消除回合，自动在棋盘上锻造 1 颗彩虹炸弹！", null),
        ["active_cross_laser"] = ("【主动】轨道十字炮", "点击棋盘任意宝石，发射十字激光清空整行 + 整列！冷却 12 秒", null),
        ["active_prism_forge"] = ("【主动】棱彩点化", "点击棋盘任意宝石，立刻将其转化为彩虹炸弹！冷却 15 秒", null),
        ["active_time_freeze"] = ("【主动】静滞力场", "冻结所有敌人 5.5 秒，期间所有三消伤害 +40%！冷却 18 秒", null),
        ["star_meteor"] = ("星界陨石", "每累计造成 900 点伤害，召唤陨石对全场敌人造成 180 点 AOE 伤害！", null),
        ["combo_perpetual"] = ("连锁永动 II", "每次达成 Combo ≥ 4 时，自动在棋盘随机锻造 2 颗特殊砖块！", "连击 II"),
        ["active_chaos_shuffle"] = ("【主动】混沌重铸", "立刻重洗整个棋盘，并随机锻造 3 颗特殊砖块！冷却 16 秒", null)
    };

    /// <summary>Gets the localized UI string for <paramref name="key" />.</summary>
    public static string Tr(string lang, string key)
    {
        if (!_ui.TryGetValue(key, out var pair))
            return key;
        return string.Equals(lang, LangEn, StringComparison.OrdinalIgnoreCase) ? pair.En : pair.Zh;
    }

    /// <summary>Gets localized rarity label.</summary>
    public static string TrRarity(string lang, AugmentRarity rarity) => rarity switch
    {
        AugmentRarity.Prismatic => Tr(lang, "rarity.prismatic"),
        AugmentRarity.Gold => Tr(lang, "rarity.gold"),
        _ => Tr(lang, "rarity.silver")
    };

    /// <summary>Gets localized (Name, Description, ChainBadge) for an augment.</summary>
    public static (string Name, string Description, string? ChainBadge) TrAugment(string lang, AugmentDefinition def)
    {
        ArgumentNullException.ThrowIfNull(def);
        if (string.Equals(lang, LangEn, StringComparison.OrdinalIgnoreCase))
            return (def.Name, def.Description, def.ChainBadge);

        return _augmentsZh.TryGetValue(def.Id, out var zh)
            ? (zh.NameZh, zh.DescZh, zh.BadgeZh)
            : (def.Name, def.Description, def.ChainBadge);
    }

    /// <summary>Creates a Godot <see cref="Theme" /> configured with CJK-capable system fonts.</summary>
    public static Theme CreateLocalizedTheme()
    {
        var font = new SystemFont
        {
            FontNames =
            [
                "Noto Sans CJK SC",
                "Microsoft YaHei",
                "PingFang SC",
                "WenQuanYi Micro Hei",
                "Droid Sans Fallback",
                "Sans-Serif"
            ]
        };

        return new Theme
        {
            DefaultFont = font,
            DefaultFontSize = 16
        };
    }
}
