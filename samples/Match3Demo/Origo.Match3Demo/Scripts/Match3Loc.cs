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

    /// <summary>
    ///     Default UI language: English on WebAssembly (no host CJK system fonts),
    ///     Simplified Chinese on desktop builds.
    /// </summary>
    public static string DefaultLanguage => OS.HasFeature("web") ? LangEn : LangZh;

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
        ["menu.diff.normal"] = ("难度：普通模式（休闲三消）", "Difficulty: Normal (Casual Match-3)"),
        ["menu.diff.bloodmoon"] = ("难度：血月进阶（高难构筑）", "Difficulty: Blood Moon (Tactical)"),
        ["menu.prop.start"] = ("掀开天鹅绒 · 开启新局", "LIFT SHROUD · NEW RUN"),
        ["menu.prop.resume"] = ("银弩 · 返回当前战局", "RESUME HUNT"),
        ["menu.prop.continue"] = ("猎魔编年史 · 读档", "LOAD CHRONICLE"),
        ["menu.prop.load"] = ("封蜡存档卷轴", "LOAD SAVES"),
        ["menu.prop.asc_silver"] = ("星盘 · 银月 A0", "ORRERY · A0 SILVER"),
        ["menu.prop.asc_blood"] = ("血蚀星盘 · A{0}", "ECLIPSE DIAL · A{0}"),
        ["menu.prop.lang"] = ("羊皮手札 · 中文", "FOLIO · ENGLISH"),
        ["menu.prop.quit"] = ("熄灭烛火", "QUIT"),
        ["menu.scroll.1"] = ("封蜡卷轴 · 壹", "ARCHIVE I"),
        ["menu.scroll.2"] = ("封蜡卷轴 · 贰", "ARCHIVE II"),
        ["menu.scroll.3"] = ("封蜡卷轴 · 叁", "ARCHIVE III"),
        ["menu.scroll.unsealed"] = ("空白卷轴", "Unsealed"),
        ["menu.whisper.idle"] = ("点击书桌上的圣器互动 — 拨动星盘调节 A0–A15 血月蚀度，掀开天鹅绒开启猎魔", "Click any heirloom on the desk — turn the Eclipse Orrery (A0–A15) or lift the shroud to hunt"),
        ["menu.whisper.start"] = ("【开启新局】掀开绣金猩红桌布，在当前血月蚀度下开启猎魔征程", "[NEW RUN] Peel back the gold-embroidered velvet shroud under the current eclipse tier"),
        ["menu.whisper.resume"] = ("【返回战局】拾起银弩箭矢，无缝回到正在进行的猎魔对局", "[RESUME] Take up the silver bolt and seamlessly return to your active run"),
        ["menu.whisper.continue"] = ("【继续上次进度】翻开皮革编年史，读取最近一次自动/手动存档", "[CONTINUE] Open the leather Chronicle Grimoire to resume your most recent save"),
        ["menu.whisper.continue_empty"] = ("【编年史空白】尚无可用存档记录，请先掀开桌布开始新冒险", "[CHRONICLE EMPTY] No saved hunt recorded yet — lift the shroud to start a new run"),
        ["menu.whisper.load"] = ("【封蜡存档卷轴】展开或收起 3 份封蜡存档卷轴（左键读档 · 右键删除）", "[ARCHIVE SCROLLS] Unfurl the 3 wax-sealed save scrolls (Left-Click Load · Right-Click Delete)"),
        ["menu.whisper.asc"] = ("【血蚀 A{0} · {1}】{2}（左键/滚轮 +1 · 右键 -1）", "[A{0} · {1}] {2} (L-Click/Wheel +1 · R-Click -1)"),
        ["menu.codex.btn"] = ("❖ 血契总览 (A{0}/15)", "❖ Blood Codex (A{0}/15)"),
        ["menu.codex.title"] = ("血月蚀度 · 十五重血契典籍", "BLOOD MOON ASCENSION · 15-TIER CODEX"),
        ["menu.codex.sub"] = ("机制逐级叠加 · 蚀度越高血月越赤红，窗外星象与魔物军团随之异变", "All unlocked tiers stack cumulatively · Deeper eclipses crimson the chamber & evolve foes"),
        ["menu.codex.cleared"] = ("✦ 已征服", "✦ CONQUERED"),
        ["menu.codex.active"] = ("◆ 已激活", "◆ ACTIVE"),
        ["menu.codex.selected"] = ("★ 当前选中", "★ SELECTED"),
        ["menu.codex.close"] = ("合上血契典籍", "Close Codex"),
        ["menu.codex.highest"] = ("最高征服记录：A{0}", "Highest Conquered: A{0}"),
        ["menu.codex.none_cleared"] = ("尚未留下征服印记", "No Conquered Seal Yet"),
        ["menu.whisper.lang"] = ("【羽毛笔手札】点击蘸墨切换界面语言（简体中文 ⇄ English）", "[ILLUMINATED FOLIO] Dip the quill to toggle interface language (English ⇄ 简体中文)"),
        ["menu.whisper.quit"] = ("【熄灭烛火】扣上黄铜熄烛器，合上今夜的猎魔书房", "[SNUFF CANDLE] Lower the brass snuffer to extinguish the study candle and exit"),
        ["menu.whisper.scroll_load"] = ("【左键读取】解开「{0}」封蜡立即继续征程（右键点击可销毁该卷轴）", "[LEFT-CLICK LOAD] Break the wax seal on {0} to resume seamlessly (Right-Click to delete)"),
        ["menu.whisper.scroll_empty"] = ("【空白羊皮卷】{0} 尚无封存记录", "[BLANK PARCHMENT] {0} holds no sealed record yet"),
        ["menu.whisper.scrolls_open"] = ("点击展开的封蜡卷轴载入猎魔存档 — 再次点击左侧卷轴匣收起", "Click an unfurled wax-sealed scroll to load a save — click the scroll rack to close"),
        ["hud.ascension"] = ("【血蚀 A{0}】", "[A{0}]"),
        ["shop.wax_sealed"] = ("◆ 血蜡封印 +{0}g", "◆ Wax Seal +{0}g"),
        ["draft.shared_reroll"] = ("↻ 共享刷新 ({0})", "↻ Shared ({0})"),
        ["menu.back"] = ("返回主菜单", "Back"),
        ["hud.score"] = ("得分", "SCORE"),
        ["hud.combo"] = ("连击", "COMBO"),
        ["hud.wave"] = ("波次", "WAVE"),
        ["hud.kills"] = ("击杀", "KILLS"),
        ["hud.augments"] = ("强化", "AUGMENTS"),
        ["hud.next"] = ("下次三选一", "Next"),
        ["hud.new_run"] = ("新局", "New Run"),
        ["hud.auto_save"] = ("快速存档", "Auto Save"),
        ["hud.pause"] = ("⏸ 暂停", "⏸ Pause"),
        ["hud.resume"] = ("▶ 继续", "▶ Resume"),
        ["hud.menu"] = ("主菜单", "Menu"),
        ["pause.title"] = ("战局已暂停", "HUNT PAUSED"),
        ["pause.sub"] = ("棋盘与血月战场均已静止（按 P / Esc 继续）", "Board and battlefield are paused (Press P / Esc to resume)"),
        ["pause.resume"] = ("▶ 继续战斗", "▶ Resume Hunt"),
        ["pause.menu"] = ("返回主菜单", "Return to Menu"),
        ["hud.save"] = ("存档", "Save"),
        ["hud.load"] = ("读档", "Load"),
        ["hud.del"] = ("删", "Del"),
        ["hud.empty"] = ("(空)", "(empty)"),
        ["hud.skills_hint"] = ("❖ 主动圣器槽 · 待海克斯解锁", "❖ Active Relic Slot · Locked"),
        ["hud.slots"] = ("存档", "Saves"),
        ["hud.sfx_on"] = ("♪ 音效", "♪ SFX"),
        ["hud.sfx_off"] = ("✕ 静音", "✕ Mute"),
        ["hud.fullscreen"] = ("全屏", "Full"),
        ["hud.windowed"] = ("窗口", "Win"),
        ["pause.bgm_on"] = ("♪ 音乐：开", "♪ Music: On"),
        ["pause.bgm_off"] = ("✕ 音乐：关", "✕ Music: Off"),
        ["hud.autocast_on"] = ("⚡自动\n已开启", "⚡AUTO\nON"),
        ["hud.autocast_off"] = ("✋手动\n右键放", "✋MANUAL\nR-CLICK"),
        ["hud.ready"] = ("就绪", "READY"),
        ["hud.aiming"] = ("瞄准中...", "AIMING..."),
        ["hud.aim_banner"] = ("正在瞄准 [{0}]：点击棋盘任意宝石释放（右键 / Esc 取消）", "AIMING [{0}]: Click any gem on the board (Right-Click / Esc to cancel)"),
        ["draft.header"] = ("海克斯强化 · 抉择", "CHOOSE AN AUGMENT"),
        ["draft.subtitle"] = ("择一圣契 · 铭刻于今夜猎魔血脉", "Choose one relic pact to empower tonight's hunt"),
        ["draft.select"] = ("铭刻圣契", "CLAIM PACT"),
        ["draft.slot_reroll"] = ("↻ 本槽刷新 ({0})", "↻ Slot ({0})"),
        ["draft.slot_used"] = ("已刷新", "Used"),
        ["hud.stage"] = ("关卡", "STAGE"),
        ["hud.sanctum"] = ("圣坛", "SHIELD"),
        ["hud.gold"] = ("金币", "GOLD"),
        ["shop.title"] = ("血月教堂黑市", "BLOOD-MOON BLACK MARKET"),
        ["shop.controls_hint"] = ("左键购买圣物  •  右键锁定货位", "Left-Click Buy  •  Right-Click Lock"),
        ["shop.reward"] = ("第 {0} 关凯旋！本关收益 +{5}g（基础 +{1} • 三消 +{2} • 无伤 +{3} • 利息 +{4}）", "Stage {0} Cleared! Earned +{5}g (Base +{1} • Score +{2} • No-Hit +{3} • Interest +{4})"),
        ["shop.buy"] = ("购买 {0}g", "Buy {0}g"),
        ["shop.sold"] = ("已售罄", "SOLD"),
        ["shop.lock"] = ("锁定", "Lock"),
        ["shop.locked"] = ("已锁定", "Locked"),
        ["shop.reroll"] = ("↻ 刷新货架 ({0}g)", "↻ Reroll Shop ({0}g)"),
        ["shop.reroll_free"] = ("↻ 免费刷新 ({0})", "↻ Free Reroll ({0})"),
        ["shop.next_stage"] = ("出发：下一关 →", "Next Stage →"),
        ["shop.evolve"] = ("血月锻造（免费）：{0} → ❖ {1}", "Blood-Moon Forge (FREE): {0} → ❖ {1}"),
        ["shop.pair_hint"] = ("★ 超武配对！", "★ Evolution Pair!"),
        ["shop.sec.weapons"] = ("武器栏", "WEAPONS"),
        ["shop.sec.relic"] = ("圣物配饰", "RELICS"),
        ["shop.sec.merc"] = ("哥特佣兵", "SQUAD"),
        ["shop.sec.supply"] = ("卷轴补给", "SUPPLIES"),
        ["shop.kind.weapon"] = ("武器", "WEAPON"),
        ["shop.kind.accessory"] = ("圣物", "RELIC"),
        ["shop.kind.merc"] = ("佣兵", "MERC"),
        ["shop.kind.heal"] = ("补给", "ELIXIR"),
        ["shop.kind.scroll"] = ("卷轴", "SCROLL"),
        ["shop.elixir.name"] = ("圣银修补圣水", "Sanctum Repair Elixir"),
        ["shop.elixir.desc"] = ("恢复圣坛耐久，满血 +1 上限", "Heals Sanctum (+1 Max HP if full)"),
        ["shop.scroll.name"] = ("海克斯契约卷轴", "Hextech Contract Scroll"),
        ["shop.scroll.desc"] = ("立即开启一次额外海克斯抉择", "Opens an extra Hextech Augment draft"),
        ["shop.roster"] = ("当前武装", "LOADOUT"),
        ["shop.mercs_hint"] = ("点击佣兵调整环阵方位：", "Click mercenary to rotate formation:"),
        ["wing.top"] = ("北阵", "North"),
        ["wing.mid"] = ("中阵", "East"),
        ["wing.bot"] = ("南阵", "South"),
        ["rarity.silver"] = ("白银", "SILVER"),
        ["rarity.gold"] = ("黄金", "GOLD"),
        ["rarity.prismatic"] = ("棱彩", "PRISMATIC"),
        ["gameover.title"] = ("圣坛失守", "FALLEN TO THE NIGHT"),
        ["gameover.sub"] = ("血族军团突破了猎人的银质结界！", "The Blood Moon legion breached your silver ward!"),
        ["gameover.summary"] = ("得分：{0}  •  击杀：{1}\n波次：{2}  •  强化：{3}  •  最高连击：x{4}", "Score: {0}  •  Kills: {1}\nWave: {2}  •  Augments: {3}  •  Best Combo: x{4}"),
        ["gameover.retry"] = ("再来一局", "Try Again"),
        ["gameover.load"] = ("读取最近存档", "Load Last Save"),
        ["summary.copy"] = ("复制战报", "Copy Build"),
        ["summary.copied"] = ("已复制!", "Copied!"),
        ["summary.weapons"] = ("武器", "Weapons"),
        ["summary.augments_none"] = ("无", "None"),
        ["onboard.step1"] = ("引导 1/3：点击或拖拽交换相邻宝石三消，即可驱动猎魔人向右侧魔物潮开火", "Tip 1/3: Click or drag adjacent gems to match 3+ and fire volleys at the horde"),
        ["onboard.step2"] = ("引导 2/3：四连或 L/T 消除可锻造直线激光、范围炸弹与彩虹球！", "Tip 2/3: Match 4+ or L/T shapes to forge Line, Bomb, and Color Bomb specials!"),
        ["onboard.step3"] = ("引导 3/3：清空波次即可开启血月黑市 — 武器搭配专属圣物可合成超武！", "Tip 3/3: Clear the wave to open the Shop — pair weapons with relics to evolve!"),
        ["onboard.dismiss"] = ("知道了", "Got it"),
        ["hud.boss"] = ("【首领降临】", "[BOSS]"),
        ["hud.endless"] = ("无尽", "ENDLESS"),
        ["victory.title"] = ("黎明破晓 · 通关胜利！", "DAWN BREAKS — VICTORY!"),
        ["victory.sub"] = ("你击败了血月三章大领主，守护了圣坛！（已完成全部 9 关）", "You vanquished all 3 Chapter Lords and cleared all 9 stages!"),
        ["victory.endless"] = ("进入血月无尽模式", "Enter Endless Mode"),
        ["victory.replay"] = ("再来一局", "Play Again")
    };

    private static readonly Dictionary<string, (string NameZh, string DescZh, string? BadgeZh)> _augmentsZh = new(StringComparer.Ordinal)
    {
        ["sharp_blade"] = ("锐利魔刃", "所有三消攻击的基础伤害提升 25%。\n（最多叠加 3 次）", null),
        ["combo_mastery_1"] = ("连击精通 I", "每次连锁反应（2+ 连击）额外提供 +22% 伤害。解锁【连击链】。", "连击 I"),
        ["bomb_mastery_1"] = ("爆破专精 I", "特殊砖块（射线、炸弹、彩球）造成的伤害提升 +35%。解锁【爆破链】。", "爆破 I"),
        ["frost_aura_1"] = ("寒霜光环 I", "所有逼近的敌人移动速度永久降低 18%。解锁【控场链】。", "控场 I"),
        ["lucky_crit"] = ("奥术精准 I", "每次攻击有 20% 概率暴击，造成 1.65× 伤害。解锁【暴击链】。", "暴击 I"),
        ["swift_board"] = ("迅捷落子 I", "交换、消除与下落动画速度加快 22%。解锁【节奏链】。", "节奏 I"),
        ["cd_haste"] = ("海克斯急速", "所有主动技能的冷却时间缩短 22%。（最多叠加 2 次）", null),
        ["heavy_knockback"] = ("重击震退 II", "单次伤害达到 75 时，将最前方的敌人击退 0.85 格。", "控场 II"),
        ["color_red_fury"] = ("红宝石狂热", "消除红宝石时，本次攻击伤害额外提升 +45%！", null),
        ["color_blue_charge"] = ("蓝宝石导能", "每消除 1 颗蓝宝石，所有主动技能冷却缩短 0.35 秒。", null),
        ["bomb_2x2"] = ("方块爆破 II", "任意 2×2 同色方块也能直接合成 3×3 炸弹！解锁【巨型炸弹】。", "爆破 II"),
        ["combo_frost_nova"] = ("寒冰连锁 II", "达成 3 次连击时冻结全场敌人 1.8 秒！\n解锁【时间膨胀】。", "连击 II"),
        ["natural_special_1"] = ("天降奇兵 I", "重力补落的新宝石有 5.5% 概率天生为特殊砖块。解锁【棱镜链】。", "棱镜 I"),
        ["dual_cross_line"] = ("双生十字射线 II", "横消与竖消射线升级为同时清除整行 + 整列的十字激光！", "棱镜 II"),
        ["crit_overload"] = ("暴击过载 II", "暴击率额外 +18%，且暴击倍率提升至 2.15×！", "暴击 II"),
        ["color_reduce_4"] = ("色彩精简", "棋盘宝石颜色从 5 色减少至 4 色（4 色下 3+ 连击/四消仍触发全队爆发与血镰亲和）！", null),
        ["greedy_overflow"] = ("贪婪溢伤", "击杀敌人后穿透到下一名敌人的溢出伤害额外放大 +35%！", null),
        ["last_stand"] = ("绝境反击", "每局限 1 次：敌人首次触碰主角时不致死，而是将全体敌人震退回半场！", null),
        ["color_green_convert"] = ("翡翠共振", "消除绿翡翠时，随机将场上 1 颗普通宝石染成数量最多的颜色。", null),
        ["overkill_detonate"] = ("过载收割", "击杀敌人时有 55% 概率在棋盘随机锻造 1 颗射线特殊砖块（每回合最多 1 次）。", null),
        ["active_pinpoint_bomb"] = ("【主动】定点爆破", "点击棋盘任意宝石，立刻引爆 3×3（巨型核芯为 5×5）范围！冷却 10 秒", null),
        ["active_shockwave"] = ("【主动】斥力冲击波", "立刻将所有敌人击退 3.5 格并短暂冻结！冷却 14 秒", "控场 II"),
        ["board_expand_9"] = ("巨型棋盘 I (9×9)", "棋盘实时扩展至 9×9，解锁更高连击与特殊块！解锁【10×10】。", "棋盘 I"),
        ["board_expand_10"] = ("超级棋盘 II (10×10)", "棋盘实时扩展至 10×10 超大宝石矩阵！", "棋盘 II"),
        ["bomb_mega_5x5"] = ("热核爆破 III", "所有炸弹范围扩大为 5×5 巨型爆破，且特殊块伤害额外 +35%！", "爆破 III"),
        ["combo_time_dilation"] = ("时空连锁 III", "棋盘处于消除或下落动画期间，右侧敌人时间流速降低 75%！", "连击 III"),
        ["alchemy_color_bomb"] = ("炼金棱镜 III", "彩虹炸弹消除目标颜色时，每颗同色宝石都会触发 3×3 连环爆破！", "棱镜 III"),
        ["free_swap"] = ("自由换位 II", "允许任意相邻两格自由换位，即使未构成三消也不会回弹！", "节奏 II"),
        ["color_bomb_factory"] = ("彩球工厂", "每完成 5 次有效消除回合，自动在棋盘上锻造 1 颗彩虹炸弹！", null),
        ["active_cross_laser"] = ("【主动】轨道十字炮", "点击棋盘任意宝石，发射十字激光清空整行 + 整列！冷却 12 秒", null),
        ["active_prism_forge"] = ("【主动】棱彩点化", "点击棋盘任意宝石，立刻将其转化为彩虹炸弹！冷却 15 秒", null),
        ["active_time_freeze"] = ("【主动】静滞力场", "冻结所有敌人 5.5 秒，期间所有三消伤害 +40%！冷却 18 秒", null),
        ["star_meteor"] = ("星界陨石", "每累计造成 900 点伤害，召唤陨石对全场敌人造成 180 点 AOE 伤害！", null),
        ["combo_perpetual"] = ("连锁永动 II", "每次达成 4+ 连击时，自动在棋盘随机锻造 1 颗特殊砖块（每回合 1 次）！", "连击 II"),
        ["active_chaos_shuffle"] = ("【主动】混沌重铸", "立刻重洗整个棋盘，并随机锻造 3 颗特殊砖块！冷却 16 秒", null),
        ["fate_dice"] = ("命运骰子", "每次海克斯抉择时，每个槽位的独立刷新次数 +1！（最多叠加 2 次）", null),
        ["topaz_gold"] = ("黄玉淘金", "每次消除黄玉宝石的连击层额外获得 +2 金币（每关上限 20 金币）！", null),
        ["merc_arsenal"] = ("圣银军械", "所有雇佣的哥特佣兵伤害 +40%，攻击速度 +25%！（最多叠加 2 次）", null),
        ["black_market_vip"] = ("黑市贵宾", "血月黑市商店全场商品价格永久享 8 折优惠！", null),
        ["four_choices"] = ("四选一圣典", "之后所有海克斯抉择从 3 选 1 永久升级为 4 选 1！", null),
        ["compound_chalice"] = ("复利圣杯", "战后金币利息上限从 +5 提升至 +12！", null),
        ["blood_loan"] = ("血月横财", "立刻获得 +45 金币，且全局武器伤害永久 +15%！", null),
        ["merc_commander"] = ("军团统帅", "佣兵同时部署上限 +2（最多 5 名佣兵共同作战）！", null),
        ["master_smith"] = ("天才铁匠", "所有武器只需升至 Lv.3 即可提前在黑市进化为超级武器！", null),
        ["blood_prophet"] = ("血月预言家", "海克斯单槽刷新保底不降稀有度，且每次进入黑市赠送 2 次免费刷新！", null),
        ["god_longinus"] = ("【神兵】朗基努斯圣枪", "棱彩独有神兵：每完成 3 次三消，\n发射贯穿整片战场的弑神圣光矛！", null),
        ["god_eclipse_watch"] = ("【神兵】血月日食怀表", "棱彩独有神兵：全体敌人永久减速 18%，每 14 秒触发 1.45 秒血月时停与冲击波！", null)
    };

    private static readonly Dictionary<string, (string NameZh, string DescZh)> _arsenalZh = new(StringComparer.Ordinal)
    {
        ["silver_crossbow"] = ("猎魔银弩", "双发银弩穿透最近两敌 • 进化配【银箭袋】"),
        ["silver_crossbow.evo"] = ("血月暴雨连弩", "【超武】穿透银光齐射并击退"),
        ["holy_water"] = ("圣水燃烧瓶", "砸向最密怪群 • 减速灼烧"),
        ["holy_water.evo"] = ("炼狱圣焰地毯", "【超武】大范围蓝金圣火焚烧"),
        ["whirl_blade"] = ("旋风银刃", "环绕切割贴身怪 • 配【齿轮】"),
        ["whirl_blade.evo"] = ("永动斩首双镰", "【超武】大范围血银双镰环切"),
        ["storm_staff"] = ("天罚雷杖", "跨屏连锁闪电 • 配【雷徽】"),
        ["storm_staff.evo"] = ("苍穹审判雷狱", "【超武】多目标天雷并净化锁块"),
        ["blood_scythe"] = ("血族吸血刃", "锁定精英斩杀 • 配【圣杯】"),
        ["blood_scythe.evo"] = ("德古拉噬魂剑阵", "【超武】斩杀精英并回复护盾"),
        ["sanctum_hammer"] = ("圣殿重锤", "360°震地击飞周围怪群"),
        ["sanctum_hammer.evo"] = ("震地裂穹圣锤", "【超武】超大范围击飞并减速"),
        ["longinus_spear"] = ("朗基努斯圣枪", "【神兵】穿透全场的弑神光矛"),
        ["eclipse_watch"] = ("血月日食怀表", "【神兵】全局减速与周期时停"),
        ["silver_quiver"] = ("穿甲银箭袋", "武器增伤 • 进化【银弩】"),
        ["alchemy_tar"] = ("炼金焦油壶", "范围减速 • 进化【圣水瓶】"),
        ["clockwork_gear"] = ("发条齿轮", "佣兵加速 • 进化【旋风刃】"),
        ["lightning_crest"] = ("避雷圣徽", "暴击提升 • 进化【雷杖】"),
        ["crimson_chalice"] = ("猩红圣杯", "护盾上限 • 进化【吸血刃】"),
        ["forged_anvil"] = ("重铸铁砧", "强化击退 • 进化【重锤】"),
        ["merc_paladin"] = ("圣殿盾卫", "黄玉联动 • 圣坛震地击退"),
        ["merc_crossbow"] = ("教会弩手", "蓝宝联动 • 三连银弩齐射"),
        ["merc_nun"] = ("驱魔修女", "翡翠联动 • 圣水减速净化"),
        ["merc_whip"] = ("狂热鞭手", "红宝联动 • 血银长鞭割草")
    };

    private static readonly (string NameZh, string DescZh)[] _ascensionZh =
    [
        ("银月守望", "标准 9 关银月巡猎体验，无额外血契惩罚。"),
        ("躁动兽潮", "精英魔物更早且更密集混入波次（魔物基础生命小幅提升）。"),
        ("残损圣坛", "开局圣坛护盾上限由 5 降至 4。"),
        ("蔓延咒锁", "棋盘诅咒锁块上限 +2；自第 2 关起开局预锁 2 格宝石。"),
        ("贪婪黑市", "黑市商品涨价 15%；商店刷新起始费用由 4g 升至 8g。"),
        ("绯红狂潮", "波次间隔缩短、怪群数量 +1、全体魔物移速加快。"),
        ("铁壁霸体", "精英击退抗性提升至 78%，受击退后获得 1.6 秒 -40% 霸体减伤。"),
        ("血月什一税", "无伤通关金币奖励减半；海克斯三选一改为全局共享 1 次免费刷新。"),
        ("双重咒印", "女妖与首领施加的诅咒锁块升级为 2 层封印（首消裂解、次消净化）。"),
        ("血契铸兵", "武器进化门槛提升至 Lv.5（铁匠 Lv.4），但超武对 30% 血以下敌人 +15% 处决伤害。"),
        ("血石侵蚀", "关卡中途降下不可交换的【血石】障碍；邻消或爆破击碎可获 +3g 与 -1.5 秒技能冷却！"),
        ("猩红狂怒", "敌人闯入圣坛内圈 1/3 区域时移速飙升 +45%；首领单次爆发承伤上限收紧。"),
        ("封蜡黑市", "黑市货架每轮随机 1 格被血蜡封印，需额外支付 +4g 启封方可购买。"),
        ("色盾精英", "精英魔物生成时携带 4 色宝石结界护盾；对应颜色宝石/佣兵造成 2.0× 破盾伤害并减速！"),
        ("灾厄大领主", "三章大首领血量跌破 55% 时触发专属二阶段机制（蝠群护卫/双层咒印/血月狂涌）。"),
        ("终末血蚀", "第 9 关击败德古拉后触发【双领主终末试炼】；通关后不再自动免费回血。")
    ];

    /// <summary>Gets localized (Name, Summary) for Blood-Moon Ascension tier <paramref name="level" /> (0..15).</summary>
    public static (string Name, string Summary) TrAscension(string lang, int level)
    {
        var idx = Match3Balance.ClampAscension(level);
        var def = Match3Balance.AllAscensionTiers[idx];
        if (string.Equals(lang, LangEn, StringComparison.OrdinalIgnoreCase))
            return (def.NameEn, def.SummaryEn);
        return _ascensionZh[idx];
    }

    /// <summary>Gets localized (Name, Description) for a weapon, accessory, or mercenary.</summary>
    public static (string Name, string Description) TrArsenal(string lang, string id, string fallbackName, string fallbackDesc, bool evolved = false)
    {
        if (string.Equals(lang, LangEn, StringComparison.OrdinalIgnoreCase))
            return (fallbackName, fallbackDesc);

        var key = evolved ? $"{id}.evo" : id;
        if (_arsenalZh.TryGetValue(key, out var zh))
            return zh;
        if (_arsenalZh.TryGetValue(id, out var baseZh))
            return baseZh;
        return (fallbackName, fallbackDesc);
    }

    /// <summary>Gets the localized UI string for <paramref name="key" />.</summary>
    public static string Tr(string lang, string key)
    {
        if (!_ui.TryGetValue(key, out var pair))
            return key;
        var text = string.Equals(lang, LangEn, StringComparison.OrdinalIgnoreCase) ? pair.En : pair.Zh;
        return FormatForPlatform(text);
    }

    /// <summary>
    ///     Replaces decorative Unicode symbols unsupported by Godot's built-in
    ///     WebAssembly fallback font with clean ASCII equivalents on Web builds,
    ///     while leaving desktop builds untouched.
    /// </summary>
    public static string FormatForPlatform(string text)
    {
        if (string.IsNullOrEmpty(text) || !OS.HasFeature("web"))
            return text;

        return text
            .Replace("❖ ", string.Empty, StringComparison.Ordinal)
            .Replace("❖", "+", StringComparison.Ordinal)
            .Replace("✦ ", string.Empty, StringComparison.Ordinal)
            .Replace(" ✦", string.Empty, StringComparison.Ordinal)
            .Replace("✦", "*", StringComparison.Ordinal)
            .Replace("◆", "#", StringComparison.Ordinal)
            .Replace("◇", "-", StringComparison.Ordinal)
            .Replace("⚜ ", string.Empty, StringComparison.Ordinal)
            .Replace("⚜", string.Empty, StringComparison.Ordinal)
            .Replace("♪ ", string.Empty, StringComparison.Ordinal)
            .Replace("♪", string.Empty, StringComparison.Ordinal)
            .Replace("✕ ", "X ", StringComparison.Ordinal)
            .Replace("✕", "X", StringComparison.Ordinal)
            .Replace("⚡", string.Empty, StringComparison.Ordinal)
            .Replace("✋", string.Empty, StringComparison.Ordinal)
            .Replace("⏸ ", "|| ", StringComparison.Ordinal)
            .Replace("⏸", "||", StringComparison.Ordinal)
            .Replace("▶ ", "> ", StringComparison.Ordinal)
            .Replace("▶", ">", StringComparison.Ordinal)
            .Replace("◀ ", "< ", StringComparison.Ordinal)
            .Replace("◀", "<", StringComparison.Ordinal)
            .Replace("▴", "^", StringComparison.Ordinal)
            .Replace("▾", "v", StringComparison.Ordinal)
            .Replace("↻ ", string.Empty, StringComparison.Ordinal)
            .Replace("↻", "R", StringComparison.Ordinal)
            .Replace("→", "->", StringComparison.Ordinal)
            .Replace("⇄", "<->", StringComparison.Ordinal)
            .Replace("★", "*", StringComparison.Ordinal)
            .Replace("■", "*", StringComparison.Ordinal)
            .Replace("●", "*", StringComparison.Ordinal)
            .Replace("⬢", "*", StringComparison.Ordinal)
            .Replace("▲", "*", StringComparison.Ordinal)
            .Replace("─", "-", StringComparison.Ordinal)
            .Replace("：", ": ", StringComparison.Ordinal)
            .Replace("、", ", ", StringComparison.Ordinal);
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

    private static SystemFont? _displaySerifFont;

    /// <summary>Gets a Gothic CJK-capable serif display font for ceremonial titles, tarot headers, and scrolls.</summary>
    public static Font GetDisplaySerifFont()
    {
        if (OS.HasFeature("web"))
            return ThemeDB.FallbackFont;

        return _displaySerifFont ??= new SystemFont
        {
            FontNames =
            [
                "Noto Serif CJK SC",
                "Source Han Serif SC",
                "Songti SC",
                "SimSun",
                "Noto Sans CJK SC",
                "Serif"
            ]
        };
    }

    /// <summary>Creates a Godot <see cref="Theme" /> configured with CJK-capable system fonts.</summary>
    public static Theme CreateLocalizedTheme()
    {
        Font font = OS.HasFeature("web")
            ? ThemeDB.FallbackFont
            : new SystemFont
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
