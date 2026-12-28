using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace GhSimplifier;

internal static class ZhConverter
{
    private const uint LCMAP_SIMPLIFIED_CHINESE = 0x02000000;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int LCMapStringEx(
        string lpLocaleName,
        uint dwMapFlags,
        [In] char[] lpSrcStr,
        int cchSrc,
        [Out] char[]? lpDestStr,
        int cchDest,
        IntPtr lpVersionInformation,
        IntPtr lpReserved,
        IntPtr sortHandle);

    public static string MapCharsToSimplified(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        char[] src = input.ToCharArray();
        int len = LCMapStringEx("zh-CN", LCMAP_SIMPLIFIED_CHINESE, src, src.Length, null, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (len <= 0) return input;
        char[] dst = new char[len];
        int written = LCMapStringEx("zh-CN", LCMAP_SIMPLIFIED_CHINESE, src, src.Length, dst, len, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        return written > 0 ? new string(dst, 0, written) : input;
    }

    public static bool HasTraditionalChars(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        // Standard Simplified word "显著" contains U+8457 ('著'), which Windows LCMapStringEx erroneously maps to '着'
        string normalized = text.Replace("显著", "显Z", StringComparison.Ordinal)
                                .Replace("著名", "Z名", StringComparison.Ordinal)
                                .Replace("著作", "Z作", StringComparison.Ordinal);
        string mapped = MapCharsToSimplified(normalized);
        if (!string.Equals(normalized, mapped, StringComparison.Ordinal))
            return true;
        foreach (char c in normalized)
        {
            if (ExtraTradChars.Contains(c)) return true;
        }
        return false;
    }

    private static readonly HashSet<char> ExtraTradChars =
    [
        '裡', '裏', '祕', '砲', '佈', '臺', '檯', '颱', '噁', '妳', '牠',
        '摺', '彙', '迴', '閒', '鉅', '啓', '爲', '眞', '衆', '羣',
        '於', '餘', '佔', '併', '採', '託', '祇', '溼', '汙', '錶',
        '捲', '昇', '讚', '藉', '穀', '慾', '誌', '製', '鬆', '齣',
        '闆', '夥', '樑', '籤', '盪', '矇', '濛', '薑', '癥', '徵',
        '喫', '牀', '鑑', '係', '繫', '衝', '範', '準', '麵', '髮',
        '發', '乾', '後', '隻', '鐘', '鍾', '曆', '歷', '劃', '雲',
        '鬥', '鍊', '願', '恆', '況', '淨', '涼', '減', '決'
    ];

    public static bool HasCjk(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        foreach (char c in text)
        {
            if ((c >= 0x4E00 && c <= 0x9FFF) || (c >= 0x3400 && c <= 0x4DBF) || (c >= 0xF900 && c <= 0xFAFF))
                return true;
        }
        return false;
    }

    public static List<(char From, char To)> DiffTraditionalChars(string? text)
    {
        var list = new List<(char, char)>();
        if (string.IsNullOrEmpty(text)) return list;
        string mapped = MapCharsToSimplified(text);
        int n = Math.Min(text.Length, mapped.Length);
        for (int i = 0; i < n; i++)
        {
            if (text[i] != mapped[i])
                list.Add((text[i], mapped[i]));
            else if (ExtraTradChars.Contains(text[i]))
                list.Add((text[i], '?'));
        }
        return list;
    }

    // Applied BEFORE LCMapStringEx on Traditional source strings (sorted by descending length at runtime)
    private static readonly (string From, string To)[] PreGlossary = ((string, string)[])
    [
        ("遊戲封裝字串快取", "GGPK 字符串缓存"),
        ("遊戲封裝物件快取", "GGPK 对象缓存"),
        ("遊戲封裝", "GGPK"),
        ("星號路徑演演算法", "A* 寻路算法"),
        ("微軟正黑體", "微软雅黑"),
        ("繁體中文說明", "简体中文说明"),
        ("繁中版說明", "简体中文说明"),
        ("繁中版", "简体中文版"),
        ("全部鑑定", "全部鉴定"),
        ("鑑定", "鉴定"),
        ("圖鑑", "图鉴"),
        ("支援", "支持"),
        ("內建", "内置"),
        ("非玩家角色", "NPC"),
        ("資料視覺化", "数据可视化"),
        ("下拉選單", "下拉菜单"),
        ("核取方塊", "复选框"),
        ("重新整理", "刷新"),
        ("重新載入", "重新加载"),
        ("規劃器記錄", "规划器日志"),
        ("開啟記錄", "打开日志"),
        ("記錄輸出", "日志输出"),
        ("作業系統", "操作系统"),
        ("處理程序", "进程"),
        ("遊戲程序", "游戏进程"),
        ("滑鼠游標", "鼠标光标"),
        ("滑鼠指標", "鼠标指针"),
        ("中繼資料", "元数据"),
        ("抬頭顯示", "HUD"),
        ("遊戲幫手", "GameHelper"),
        ("流亡黯道", "流放之路"),
        ("執行檔", "可执行文件"),
        ("資料夾", "文件夹"),
        ("設定檔", "配置文件"),
        ("快取檔", "缓存文件"),
        ("記憶體", "内存"),
        ("主程式", "主程序"),
        ("副程式", "子程序"),
        ("程式碼", "代码"),
        ("預設值", "默认值"),
        ("資料庫", "数据库"),
        ("檢視器", "查看器"),
        ("伺服器", "服务器"),
        ("用戶端", "客户端"),
        ("解析度", "分辨率"),
        ("工具列", "工具栏"),
        ("側邊欄", "侧边栏"),
        ("剪貼簿", "剪贴板"),
        ("勾選框", "复选框"),
        ("演算法", "算法"),
        ("主控台", "控制台"),
        ("計數器", "计数器"),
        ("快速鍵", "快捷键"),
        ("外掛", "插件"),
        ("滑鼠", "鼠标"),
        ("游標", "光标"),
        ("視窗", "窗口"),
        ("字型", "字体"),
        ("停用", "禁用"),
        ("預設", "默认"),
        ("重設", "重置"),
        ("自訂", "自定义"),
        ("快取", "缓存"),
        ("字串", "字符串"),
        ("字元", "字符"),
        ("物件", "对象"),
        ("位址", "地址"),
        ("視覺化", "可视化"),
        ("資料", "数据"),
        ("資訊", "信息"),
        ("訊息", "消息"),
        ("檔案", "文件"),
        ("設定", "设置"),
        ("清單", "列表"),
        ("搜尋", "搜索"),
        ("進階", "高级"),
        ("檢視", "查看"),
        ("儲存", "保存"),
        ("載入", "加载"),
        ("匯入", "导入"),
        ("匯出", "导出"),
        ("網路", "网络"),
        ("連線", "连接"),
        ("專案", "项目"),
        ("螢幕", "屏幕"),
        ("拖曳", "拖拽"),
        ("捲動", "滚动"),
        ("選單", "菜单"),
        ("側欄", "侧边栏"),
        ("分頁", "标签页"),
        ("偵測", "检测"),
        ("偵錯", "调试"),
        ("除錯", "调试"),
        ("逾時", "超时"),
        ("軟體", "软件"),
        ("硬體", "硬件"),
        ("貼上", "粘贴"),
        ("布林", "布尔"),
        ("函式", "函数"),
        ("欄位", "字段"),
        ("唯讀", "只读"),
        ("迴路", "回环"),
        ("介面", "界面"),
        ("突顯", "高亮"),
        ("圖示", "图标"),
        ("機率", "几率"),
        ("藥水", "药剂"),
        ("頭目", "首领"),
        ("菁英", "精英"),
        ("魔物", "怪物"),
        ("輿圖", "异界图鉴"),
        ("計畫", "计划"),
        ("顯著", "显著"),
        ("門檻", "阈值"),
        ("透過", "通过"),
        ("藉由", "通过"),
        ("聯絡", "联系"),
        ("即時", "实时"),
        ("當機", "崩溃"),
        ("滑桿", "滑块"),
        ("點選", "点击"),
        ("影格", "帧"),
        ("指標", "指针"),
        ("程式", "程序"),
        ("後臺", "后台"),
        ("前臺", "前台"),
        ("臺灣", "台湾"),
        ("帳本", "账本"),
        ("標註", "标注"),
        ("註解", "注释"),
        ("疊層", "叠加层"),
        ("疊圖", "叠加地图"),
        ("漸層", "渐变"),
        ("貼圖", "贴图"),
        ("格線", "网格"),
        ("摺疊", "折叠"),
        ("閒置", "空闲"),
        ("套用", "应用"),
        ("新增", "添加"),
        ("建立", "创建"),
        ("佈陣", "布阵"),
        ("正體", "简体"),
    ];

    private static readonly (string From, string To)[] SortedPreGlossary =
        PreGlossary.OrderByDescending(x => x.From.Length).ToArray();

    // Applied AFTER LCMapStringEx to fix residual chars / idioms
    private static readonly (string From, string To)[] PostFixes =
    [
        ("显着", "显著"),
        ("计画", "计划"),
        ("监定", "鉴定"),
        ("图监", "图鉴"),
        ("支援", "支持"),
        ("内建", "内置"),
        ("裡", "里"),
        ("裏", "里"),
        ("祕", "秘"),
        ("砲", "炮"),
        ("佈", "布"),
        ("臺", "台"),
        ("檯", "台"),
        ("颱", "台"),
        ("噁", "恶"),
        ("妳", "你"),
        ("牠", "它"),
        ("摺", "折"),
        ("彙", "汇"),
        ("迴", "回"),
        ("閒", "闲"),
        ("鉅", "巨"),
        ("啓", "启"),
        ("爲", "为"),
        ("眞", "真"),
        ("衆", "众"),
        ("羣", "群"),
        ("於", "于"),
        ("餘", "余"),
        ("佔", "占"),
        ("併", "并"),
        ("採", "采"),
        ("託", "托"),
        ("祇", "只"),
        ("溼", "湿"),
        ("汙", "污"),
        ("錶", "表"),
        ("捲", "卷"),
        ("昇", "升"),
        ("讚", "赞"),
        ("藉", "借"),
        ("穀", "谷"),
        ("慾", "欲"),
        ("誌", "志"),
        ("製", "制"),
        ("鬆", "松"),
        ("齣", "出"),
        ("闆", "板"),
        ("夥", "伙"),
        ("樑", "梁"),
        ("籤", "签"),
        ("盪", "荡"),
        ("矇", "蒙"),
        ("濛", "蒙"),
        ("薑", "姜"),
        ("癥", "症"),
        ("徵", "征"),
        ("喫", "吃"),
        ("牀", "床"),
        ("鑑", "鉴"),
        ("係", "系"),
        ("繫", "系"),
        ("衝", "冲"),
        ("範", "范"),
        ("準", "准"),
        ("麵", "面"),
        ("髮", "发"),
        ("發", "发"),
        ("乾", "干"),
        ("後", "后"),
        ("隻", "只"),
        ("鐘", "钟"),
        ("鍾", "钟"),
        ("曆", "历"),
        ("歷", "历"),
        ("劃", "划"),
        ("雲", "云"),
        ("鬥", "斗"),
        ("鍊", "链"),
        ("願", "愿"),
        ("恆", "恒"),
        ("況", "况"),
        ("淨", "净"),
        ("涼", "凉"),
        ("減", "减"),
        ("決", "决"),
    ];

    public static string ConvertText(string input, bool convertFontNames = false)
    {
        if (string.IsNullOrEmpty(input)) return input;

        // Preserve ImGui ## / ### suffix untouched if it has no Traditional Chinese
        int hashIdx = input.IndexOf("##", StringComparison.Ordinal);
        string head = hashIdx >= 0 ? input[..hashIdx] : input;
        string tail = hashIdx >= 0 ? input[hashIdx..] : string.Empty;

        string convertedHead = ConvertSegment(head, convertFontNames);
        string convertedTail = HasTraditionalChars(tail) ? ConvertSegment(tail, convertFontNames) : tail;
        return convertedHead + convertedTail;
    }

    public static string CleanSimplifiedText(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        string s = MapCharsToSimplified(input);
        foreach (var (from, to) in PostFixes)
        {
            if (s.Contains(from, StringComparison.Ordinal))
                s = s.Replace(from, to, StringComparison.Ordinal);
        }
        return s;
    }

    private static string ConvertSegment(string segment, bool convertFontNames)
    {
        if (string.IsNullOrEmpty(segment)) return segment;
        string s = segment;
        foreach (var (from, to) in SortedPreGlossary)
        {
            if (s.Contains(from, StringComparison.Ordinal))
                s = s.Replace(from, to, StringComparison.Ordinal);
        }
        s = MapCharsToSimplified(s);
        foreach (var (from, to) in PostFixes)
        {
            if (s.Contains(from, StringComparison.Ordinal))
                s = s.Replace(from, to, StringComparison.Ordinal);
        }
        if (convertFontNames)
        {
            s = s.Replace("msjh.ttc", "msyh.ttc", StringComparison.OrdinalIgnoreCase);
            s = s.Replace("msjhbd.ttc", "msyhbd.ttc", StringComparison.OrdinalIgnoreCase);
        }
        return s;
    }
}

internal static class Program
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    private static readonly JsonSerializerOptions PrettyJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly string[] BackupDirPrefixes =
    [
        "側欄名稱備份-",
        "更新備份-",
        "介面文字備份-",
        "視窗標題備份-",
        "外掛總表備份-",
        "字型設定備份-",
    ];

    private static readonly string[] RootTradDocFiles =
    [
        "繁體中文化說明.txt",
        "第二輪介面修訂.txt",
    ];

    private static bool IsInsideBackupDir(string rootDir, string path)
    {
        string rel = Path.GetRelativePath(rootDir, path);
        string first = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
        return BackupDirPrefixes.Any(p => first.StartsWith(p, StringComparison.OrdinalIgnoreCase));
    }

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length < 2)
        {
            Console.WriteLine("Usage: GhSimplifier <audit|probe|convert|localize-names|cleanup|verify|verify-load> <gameHelperRootDir>");
            return 1;
        }

        string cmd = args[0].ToLowerInvariant();
        string rootDir = Path.GetFullPath(args[1]);
        if (!Directory.Exists(rootDir))
        {
            Console.Error.WriteLine($"Root directory not found: {rootDir}");
            return 2;
        }

        return cmd switch
        {
            "audit" => RunAudit(rootDir),
            "probe" => RunProbe(rootDir),
            "convert" => RunConvert(rootDir),
            "localize-names" => RunLocalizePluginNames(rootDir),
            "cleanup" => RunCleanup(rootDir),
            "verify" => RunVerify(rootDir),
            "verify-load" => RunVerifyLoad(rootDir),
            "inspect-font" => RunInspectFont(rootDir),
            _ => 1
        };
    }

    private static int RunVerifyLoad(string rootDir)
    {
        Console.WriteLine($"=== VERIFY .NET 10 CLR LOAD: {rootDir} ===");
        string pluginsDir = Path.Combine(rootDir, "Plugins");
        if (!Directory.Exists(pluginsDir))
        {
            Console.Error.WriteLine($"Plugins directory not found: {pluginsDir}");
            return 2;
        }

        var searchDirs = new List<string> { rootDir };
        var pluginDirs = Directory.GetDirectories(pluginsDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase).ToList();
        searchDirs.AddRange(pluginDirs);

        System.Runtime.Loader.AssemblyLoadContext.Default.Resolving += (alc, asmName) =>
        {
            string file = asmName.Name + ".dll";
            foreach (var dir in searchDirs)
            {
                string cand = Path.Combine(dir, file);
                if (File.Exists(cand))
                    return alc.LoadFromAssemblyPath(cand);
            }
            return null;
        };

        int ok = 0;
        int failed = 0;
        foreach (var dir in pluginDirs)
        {
            string name = Path.GetFileName(dir);
            string dll = Path.Combine(dir, name + ".dll");
            if (!File.Exists(dll))
                dll = Directory.GetFiles(dir, "*.dll").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault() ?? "";
            if (string.IsNullOrEmpty(dll)) continue;

            try
            {
                var asm = System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromAssemblyPath(dll);
                var types = asm.GetTypes();
                ok++;
                Console.WriteLine($"  [PASS] {name} ({Path.GetFileName(dll)}, {types.Length} types)");
            }
            catch (System.Reflection.ReflectionTypeLoadException rtle)
            {
                failed++;
                Console.Error.WriteLine($"  [FAIL] {name}: ReflectionTypeLoadException");
                foreach (var le in rtle.LoaderExceptions.Where(e => e != null).DistinctBy(e => e!.Message))
                    Console.Error.WriteLine($"         - {le!.GetType().Name}: {le.Message}");
            }
            catch (Exception ex)
            {
                failed++;
                Console.Error.WriteLine($"  [FAIL] {name}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        Console.WriteLine($"=== CLR LOAD SUMMARY: {ok} PASS, {failed} FAIL ===");
        return failed == 0 && ok > 0 ? 0 : 1;
    }

    private static int RunInspectFont(string rootDir)
    {
        Console.WriteLine("=== INSPECT FONT SETTINGS & DEFAULTS ===");
        string ghDll = Path.Combine(rootDir, "GameHelper.dll");
        using (var mod = ModuleDefinition.ReadModule(ghDll))
        {
            foreach (var t in mod.GetTypes())
            {
                if (t.Name == "State" && t.Namespace.Contains("Settings"))
                {
                    foreach (var m in t.Methods.Where(x => x.IsConstructor && x.HasBody))
                    {
                        Console.WriteLine($"  {m.FullName}:");
                        foreach (var ins in m.Body.Instructions)
                        {
                            if (ins.OpCode == OpCodes.Ldstr || ins.OpCode == OpCodes.Ldc_I4 || ins.OpCode == OpCodes.Ldc_I4_S || ins.OpCode == OpCodes.Stfld)
                            {
                                string op = ins.Operand?.ToString() ?? "";
                                if (ins.OpCode != OpCodes.Stfld || op.Contains("Font", StringComparison.OrdinalIgnoreCase) || op.Contains("Lang", StringComparison.OrdinalIgnoreCase))
                                    Console.WriteLine($"    IL_{ins.Offset:X4}: {ins.OpCode} {op}");
                            }
                        }
                    }
                }
                if (t.Name.Contains("Overlay", StringComparison.OrdinalIgnoreCase) || t.Name.Contains("Font", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var m in t.Methods.Where(x => x.HasBody && (x.Name.Contains("Font", StringComparison.OrdinalIgnoreCase) || x.Name.Contains("Apply", StringComparison.OrdinalIgnoreCase))))
                    {
                        Console.WriteLine($"  Method {m.FullName}:");
                        foreach (var ins in m.Body.Instructions)
                        {
                            if (ins.OpCode == OpCodes.Ldstr || ins.OpCode == OpCodes.Call || ins.OpCode == OpCodes.Callvirt || ins.OpCode == OpCodes.Ldc_I4 || ins.OpCode == OpCodes.Ldc_I4_S || ins.OpCode == OpCodes.Ldc_R4)
                            {
                                string op = ins.Operand?.ToString() ?? "";
                                if (op.Contains("Font", StringComparison.OrdinalIgnoreCase) || ins.OpCode == OpCodes.Ldstr || ins.OpCode == OpCodes.Ldc_R4 || ins.OpCode == OpCodes.Ldc_I4_S)
                                    Console.WriteLine($"    IL_{ins.Offset:X4}: {ins.OpCode} {op}");
                            }
                        }
                    }
                }
            }
        }
        return 0;
    }

    private static IEnumerable<MethodDefinition> EnumerateAllMethods(ModuleDefinition mod)
    {
        foreach (var t in mod.GetTypes())
        {
            foreach (var m in t.Methods)
            {
                if (m.HasBody) yield return m;
            }
        }
    }

    private static List<string> EnumerateTargetDlls(string rootDir)
    {
        var dlls = new List<string>
        {
            Path.Combine(rootDir, "GameHelper.dll"),
            Path.Combine(rootDir, "GameHelper.App.dll"),
        };
        string pluginsDir = Path.Combine(rootDir, "Plugins");
        if (Directory.Exists(pluginsDir))
        {
            foreach (var dir in Directory.GetDirectories(pluginsDir).OrderBy(d => d))
            {
                foreach (var dll in Directory.GetFiles(dir, "*.dll").OrderBy(f => f))
                {
                    string name = Path.GetFileName(dll);
                    if (name.StartsWith("System.", StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith("Nefarius.", StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase))
                        continue;
                    dlls.Add(dll);
                }
            }
        }
        return dlls.Where(File.Exists).ToList();
    }

    private static void ClearReadOnly(string path)
    {
        if (!File.Exists(path)) return;
        try
        {
            var attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReadOnly) != 0)
                File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
        }
        catch { }
    }

    private static void RunIoWithRetry(string path, Action op)
    {
        const int maxAttempts = 8;
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                ClearReadOnly(path);
                op();
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts && (ex is UnauthorizedAccessException || ex is IOException))
            {
                System.Threading.Thread.Sleep(150 * attempt);
            }
        }
    }

    private static void WriteAllTextSafe(string path, string content, Encoding encoding) =>
        RunIoWithRetry(path, () => File.WriteAllText(path, content, encoding));

    private static void MoveFileSafe(string src, string dst) =>
        RunIoWithRetry(dst, () => File.Move(src, dst, overwrite: true));

    private static void DeleteFileSafe(string path) =>
        RunIoWithRetry(path, () => File.Delete(path));

    // ==================== CONVERT ====================
    private static int RunConvert(string rootDir)
    {
        Console.WriteLine($"=== CONVERT TO SIMPLIFIED CHINESE: {rootDir} ===");
        ConvertLocalizationJsonFiles(rootDir);
        ConvertCoreAndPluginConfigs(rootDir);
        ConvertDataJsonAndIniFiles(rootDir);
        ConvertAllDllStrings(rootDir);
        try
        {
            LocalizePluginDisplayNames(rootDir);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  [WARN] Plugin display-name localization skipped: {ex.Message}");
        }
        CleanUpdateFileHashes(rootDir);
        Console.WriteLine("=== CONVERT COMPLETED ===");
        return 0;
    }

    // ==================== PLUGIN DISPLAY NAME LOCALIZATION ====================
    // The upstream Settings window renders PluginContainer.Name (assembly name) verbatim in the
    // navigation list, the page header and the plugin manager table. We inject a tiny helper
    // OverlayLocalization.__CnPluginDisplayName(name) => T("plugin.display." + name, name)
    // and wrap only the display call sites, leaving IDs / enable-checkbox IDs / metadata keys raw.
    private static int RunLocalizePluginNames(string rootDir)
    {
        Console.WriteLine($"=== LOCALIZE PLUGIN DISPLAY NAMES: {rootDir} ===");
        string ghDll = Path.Combine(rootDir, "GameHelper.dll");
        if (!File.Exists(ghDll))
        {
            Console.Error.WriteLine($"GameHelper.dll not found under {rootDir}");
            return 2;
        }
        int patched = LocalizePluginDisplayNames(rootDir);
        Console.WriteLine($"  Display call sites wrapped: {patched}");
        Console.WriteLine("=== LOCALIZE PLUGIN DISPLAY NAMES COMPLETED ===");
        return 0;
    }

    private static Instruction? NextNonNop(Mono.Collections.Generic.Collection<Instruction> il, int index)
    {
        for (int j = index + 1; j < il.Count; j++)
        {
            if (il[j].OpCode != OpCodes.Nop) return il[j];
        }
        return null;
    }

    private static bool IsDisplayCallSite(Mono.Collections.Generic.Collection<Instruction> il, int index, out string reason)
    {
        reason = "";
        Instruction? next = NextNonNop(il, index);
        if (next == null) return false;
        if (next.Operand is MethodReference nm)
        {
            if (nm.Name == "DrawNavigationItem") { reason = "navigation"; return true; }
            if (nm.Name == "Text" && nm.DeclaringType?.Name == "ImGui") { reason = "plugin-table"; return true; }
        }
        // SettingsWindow.DrawSelectedSettingsPage: SectionHeader(pluginContainer.Name, description)
        // The name value stays on the evaluation stack while the description branch is evaluated,
        // so the consuming SectionHeader call can be several instructions later.
        for (int j = index + 1; j < il.Count && j <= index + 18; j++)
        {
            var op = il[j].OpCode;
            if (op == OpCodes.Ret || op == OpCodes.Throw || op == OpCodes.Leave || op == OpCodes.Leave_S) break;
            if (il[j].Operand is MethodReference sm && sm.Name == "SectionHeader" && sm.DeclaringType?.Name == "ImGuiTheme")
            {
                reason = "section-header";
                return true;
            }
        }
        return false;
    }

    private static int LocalizePluginDisplayNames(string rootDir)
    {
        string ghDll = Path.Combine(rootDir, "GameHelper.dll");
        if (!File.Exists(ghDll)) return 0;

        byte[] rawBytes = File.ReadAllBytes(ghDll);
        using var ms = new MemoryStream(rawBytes);
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(rootDir);
        var readerParams = new ReaderParameters { AssemblyResolver = resolver, InMemory = true, ReadSymbols = false };
        using var mod = ModuleDefinition.ReadModule(ms, readerParams);

        TypeDefinition? overlayType = mod.GetType("GameHelper.Localization.OverlayLocalization");
        TypeDefinition? settingsType = mod.GetType("GameHelper.Settings.SettingsWindow");
        if (overlayType == null || settingsType == null)
        {
            Console.WriteLine("  [WARN] OverlayLocalization / SettingsWindow not found; skipping plugin name localization");
            return 0;
        }

        bool changed = false;
        MethodDefinition? helper = overlayType.Methods.FirstOrDefault(m => m.Name == "__CnPluginDisplayName");
        if (helper == null)
        {
            MethodDefinition? tMethod = overlayType.Methods.FirstOrDefault(m =>
                m.Name == "T" && m.Parameters.Count == 2 &&
                m.Parameters[0].ParameterType.FullName == "System.String" &&
                m.Parameters[1].ParameterType.FullName == "System.String");
            if (tMethod == null)
            {
                Console.WriteLine("  [WARN] OverlayLocalization.T(string,string) not found; skipping plugin name localization");
                return 0;
            }
            helper = new MethodDefinition(
                "__CnPluginDisplayName",
                MethodAttributes.Assembly | MethodAttributes.Static | MethodAttributes.HideBySig,
                mod.TypeSystem.String);
            helper.Parameters.Add(new ParameterDefinition("name", ParameterAttributes.None, mod.TypeSystem.String));
            var concat = mod.ImportReference(typeof(string).GetMethod("Concat", new[] { typeof(string), typeof(string) })!);
            var il = helper.Body.GetILProcessor();
            il.Emit(OpCodes.Ldstr, "plugin.display.");
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Call, concat);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Call, tMethod);
            il.Emit(OpCodes.Ret);
            overlayType.Methods.Add(helper);
            changed = true;
            Console.WriteLine("  [OK] Injected OverlayLocalization.__CnPluginDisplayName(string)");
        }

        int patched = 0;
        foreach (var method in settingsType.Methods)
        {
            if (!method.HasBody) continue;
            var il = method.Body.GetILProcessor();
            var instructions = method.Body.Instructions;

            // GH2 3.0.10 displays a local name in the first column, not a direct
            // PluginContainer.Name call. Translate only the displayed value: the
            // updater still needs the original name for comparisons and actions.
            if (method.Name == "DrawPluginRow")
            {
                var firstCell = instructions.SkipWhile(i => i.Operand is not MethodReference { Name: "TableNextRow" })
                    .Skip(1).SkipWhile(i => i.Operand is not MethodReference { Name: "TableNextColumn" })
                    .Skip(1).TakeWhile(i => i.Operand is not MethodReference { Name: "TableNextColumn" });
                var text = firstCell.FirstOrDefault(i => i.OpCode == OpCodes.Call &&
                    i.Operand is MethodReference { Name: "TextUnformatted", DeclaringType.Name: "ImGui" } display &&
                    display.Parameters.Count == 1 && display.Parameters[0].ParameterType.MetadataType == MetadataType.String);
                if (text?.Previous?.OpCode.Code is Code.Ldloc or Code.Ldloc_S or Code.Ldloc_0 or Code.Ldloc_1 or Code.Ldloc_2 or Code.Ldloc_3)
                {
                    il.InsertBefore(text, Instruction.Create(OpCodes.Call, helper));
                    patched++;
                    changed = true;
                    Console.WriteLine("  [PATCH] SettingsWindow.DrawPluginRow -> __CnPluginDisplayName (plugin-table)");
                }
            }

            for (int i = 0; i < instructions.Count; i++)
            {
                var ins = instructions[i];
                if (ins.OpCode != OpCodes.Callvirt && ins.OpCode != OpCodes.Call) continue;
                if (ins.Operand is not MethodReference mr) continue;
                if (mr.Name != "get_Name" || mr.DeclaringType?.Name != "PluginContainer") continue;

                Instruction? next = NextNonNop(instructions, i);
                if (next != null && next.Operand is MethodReference already && already.Name == "__CnPluginDisplayName") continue;
                if (!IsDisplayCallSite(instructions, i, out string reason)) continue;

                il.InsertAfter(ins, Instruction.Create(OpCodes.Call, helper));
                patched++;
                changed = true;
                i++;
                Console.WriteLine($"  [PATCH] SettingsWindow.{method.Name} @IL_{ins.Offset:x4} -> __CnPluginDisplayName ({reason})");
            }
        }

        if (PatchJsonHelperObjectCreationHandling(mod, resolver))
        {
            changed = true;
        }

        if (!changed) return 0;

        string tmpPath = ghDll + ".names.tmp";
        mod.Write(tmpPath, new WriterParameters { WriteSymbols = false });

        // Readback validation before replacing
        using (var verifyMod = ModuleDefinition.ReadModule(tmpPath))
        {
            var vt = verifyMod.GetType("GameHelper.Settings.SettingsWindow");
            int wrapped = 0;
            if (vt != null)
            {
                foreach (var m in vt.Methods.Where(x => x.HasBody))
                {
                    foreach (var ins in m.Body.Instructions)
                    {
                        if (ins.Operand is MethodReference r && r.Name == "__CnPluginDisplayName") wrapped++;
                    }
                }
            }
            var jhType = verifyMod.GetType("GameHelper.Utils.JsonHelper");
            bool jhFixed = jhType?.Methods.FirstOrDefault(m => m.Name == "CreateOrLoadJsonFile" && m.HasBody)?
                .Body.Instructions.Any(i => i.Operand is MethodReference r && r.Name == "set_ObjectCreationHandling") == true;
            Console.WriteLine($"  [VERIFY] patched call sites readable back: {wrapped}, JsonHelper.ObjectCreationHandling.Replace={jhFixed}");
        }

        MoveFileSafe(tmpPath, ghDll);
        return patched;
    }

    // Fix upstream JsonHelper.CreateOrLoadJsonFile<T> list-duplication bug across all GH2 versions:
    // Newtonsoft.Json's default ObjectCreationHandling.Auto appends saved list elements onto default-initialized
    // fields (SpecialMiscObjPaths / MonstersPathsToIgnore) on every launch. Rewriting the call to pass
    // new JsonSerializerSettings { ObjectCreationHandling = ObjectCreationHandling.Replace } prevents unbounded bloat.
    private static bool PatchJsonHelperObjectCreationHandling(ModuleDefinition mod, DefaultAssemblyResolver resolver)
    {
        var jhType = mod.GetType("GameHelper.Utils.JsonHelper");
        var method = jhType?.Methods.FirstOrDefault(m => m.Name == "CreateOrLoadJsonFile" && m.HasBody && m.GenericParameters.Count == 1);
        if (method == null) return false;

        var instructions = method.Body.Instructions;
        if (instructions.Any(i => i.Operand is MethodReference r && r.Name == "set_ObjectCreationHandling"))
        {
            return false;
        }

        Instruction? target = null;
        GenericInstanceMethod? targetGim = null;
        foreach (var ins in instructions)
        {
            if (ins.OpCode == OpCodes.Call &&
                ins.Operand is GenericInstanceMethod gim &&
                gim.Name == "DeserializeObject" &&
                gim.DeclaringType?.FullName == "Newtonsoft.Json.JsonConvert" &&
                gim.Parameters.Count == 1 &&
                gim.Parameters[0].ParameterType.FullName == "System.String")
            {
                target = ins;
                targetGim = gim;
                break;
            }
        }
        if (target == null || targetGim == null) return false;

        var nsScope = targetGim.DeclaringType.Scope as AssemblyNameReference;
        var nsAsm = nsScope != null ? resolver.Resolve(nsScope) : null;
        if (nsAsm == null)
        {
            Console.WriteLine("  [WARN] Newtonsoft.Json could not be resolved; skipping JsonHelper ObjectCreationHandling patch");
            return false;
        }

        var settingsDef = nsAsm.MainModule.GetType("Newtonsoft.Json.JsonSerializerSettings");
        var ochDef = nsAsm.MainModule.GetType("Newtonsoft.Json.ObjectCreationHandling");
        var convertDef = nsAsm.MainModule.GetType("Newtonsoft.Json.JsonConvert");
        if (settingsDef == null || ochDef == null || convertDef == null) return false;

        var settingsCtor = mod.ImportReference(settingsDef.Methods.First(m => m.IsConstructor && !m.IsStatic && m.Parameters.Count == 0));
        var setHandling = mod.ImportReference(settingsDef.Methods.First(m => m.Name == "set_ObjectCreationHandling" && m.Parameters.Count == 1));
        int replaceVal = Convert.ToInt32(ochDef.Fields.First(f => f.Name == "Replace").Constant);
        var deser2Open = mod.ImportReference(convertDef.Methods.First(m =>
            m.Name == "DeserializeObject" &&
            m.GenericParameters.Count == 1 &&
            m.Parameters.Count == 2 &&
            m.Parameters[0].ParameterType.FullName == "System.String" &&
            m.Parameters[1].ParameterType.FullName == "Newtonsoft.Json.JsonSerializerSettings"));
        var deser2Inst = new GenericInstanceMethod(deser2Open);
        deser2Inst.GenericArguments.Add(targetGim.GenericArguments[0]);

        var il = method.Body.GetILProcessor();
        // Replace target in-place with newobj so any branch/handler targeting it stays valid.
        target.OpCode = OpCodes.Newobj;
        target.Operand = settingsCtor;
        var iDup = Instruction.Create(OpCodes.Dup);
        var iVal = Instruction.Create(OpCodes.Ldc_I4, replaceVal);
        var iSet = Instruction.Create(OpCodes.Callvirt, setHandling);
        var iCall = Instruction.Create(OpCodes.Call, deser2Inst);
        il.InsertAfter(target, iDup);
        il.InsertAfter(iDup, iVal);
        il.InsertAfter(iVal, iSet);
        il.InsertAfter(iSet, iCall);
        if (method.Body.MaxStackSize < 6)
        {
            method.Body.MaxStackSize = 6;
        }

        Console.WriteLine($"  [PATCH] JsonHelper.CreateOrLoadJsonFile<T> -> ObjectCreationHandling.Replace ({replaceVal})");
        return true;
    }

    private static void ConvertLocalizationJsonFiles(string rootDir)
    {
        Console.WriteLine("\n--- [1/5] Merging & Simplifying Localization/*.json ---");
        var locDirs = new List<(string Label, string Dir, bool IsRoot)>
        {
            ("Root", Path.Combine(rootDir, "Localization"), true)
        };
        string pluginsDir = Path.Combine(rootDir, "Plugins");
        if (Directory.Exists(pluginsDir))
        {
            foreach (var pDir in Directory.GetDirectories(pluginsDir).OrderBy(d => d))
            {
                string lDir = Path.Combine(pDir, "Localization");
                if (Directory.Exists(lDir))
                    locDirs.Add((Path.GetFileName(pDir), lDir, false));
            }
        }

        int processed = 0;
        foreach (var (label, lDir, isRoot) in locDirs)
        {
            string hantPath = Path.Combine(lDir, "zh-Hant.json");
            string cnPath = Path.Combine(lDir, "zh-CN.json");
            if (!File.Exists(hantPath) && !File.Exists(cnPath)) continue;

            var merged = new JsonObject();
            int keptCn = 0, addedFromHant = 0, cleanedCn = 0;

            if (File.Exists(cnPath))
            {
                var cnObj = JsonNode.Parse(File.ReadAllText(cnPath, Encoding.UTF8))!.AsObject();
                foreach (var kv in cnObj)
                {
                    if (kv.Value is JsonValue jv && jv.TryGetValue<string>(out string? str) && str != null)
                    {
                        string cleaned = ZhConverter.CleanSimplifiedText(str);
                        if (cleaned != str) cleanedCn++;
                        merged[kv.Key] = cleaned;
                        keptCn++;
                    }
                    else
                    {
                        merged[kv.Key] = kv.Value?.DeepClone();
                        keptCn++;
                    }
                }
            }

            if (File.Exists(hantPath))
            {
                var hantObj = JsonNode.Parse(File.ReadAllText(hantPath, Encoding.UTF8))!.AsObject();
                foreach (var kv in hantObj)
                {
                    if (merged.ContainsKey(kv.Key)) continue;
                    if (kv.Value is JsonValue jv && jv.TryGetValue<string>(out string? str) && str != null)
                    {
                        merged[kv.Key] = ZhConverter.ConvertText(str, convertFontNames: true);
                    }
                    else
                    {
                        merged[kv.Key] = kv.Value?.DeepClone();
                    }
                    addedFromHant++;
                }
            }

            if (isRoot)
            {
                merged["plugin.display.EssenceDetector"] = "精华检测";
                merged["plugin.summary.EssenceDetector"] = "通过读取游戏内存四层检测剧情与异界地图精华，在左上角悬浮窗显示全部精华词缀及可驯服野兽精魂保留。";
            }

            string outJson = merged.ToJsonString(PrettyJsonOptions) + Environment.NewLine;
            WriteAllTextSafe(cnPath, outJson, Utf8NoBom);
            processed++;
            Console.WriteLine($"  [{label}] zh-CN.json updated: keptCn={keptCn}, cleanedCn={cleanedCn}, mergedFromHant={addedFromHant}, totalKeys={merged.Count}");
        }
        Console.WriteLine($"  Total localization folders updated: {processed}");
    }

    private static void ConvertCoreAndPluginConfigs(string rootDir)
    {
        Console.WriteLine("\n--- [2/5] Updating core_settings.json & plugins.json ---");
        string coreSettingsPath = Path.Combine(rootDir, "configs", "core_settings.json");
        if (File.Exists(coreSettingsPath))
        {
            var obj = JsonNode.Parse(File.ReadAllText(coreSettingsPath, Encoding.UTF8))!.AsObject();
            obj["UiLanguage"] = 10; // GameHelper.Localization.OverlayLanguage.ChineseSimplified
            obj["FontPathName"] = @"C:\Windows\Fonts\msyh.ttc";
            obj["FontLanguage"] = 2; // ClickableTransparentOverlay.FontGlyphRangeType.ChineseFull (full CJK to prevent missing glyphs in PoE2 mods)
            WriteAllTextSafe(coreSettingsPath, obj.ToJsonString(PrettyJsonOptions) + Environment.NewLine, Utf8NoBom);
            Console.WriteLine("  configs\\core_settings.json updated: UiLanguage=10 (ChineseSimplified), FontPathName=C:\\Windows\\Fonts\\msyh.ttc, FontLanguage=2 (ChineseFull)");
        }

        string pluginsJsonPath = Path.Combine(rootDir, "configs", "plugins.json");
        if (File.Exists(pluginsJsonPath))
        {
            var obj = JsonNode.Parse(File.ReadAllText(pluginsJsonPath, Encoding.UTF8))!.AsObject();
            obj["EssenceDetector"] = new JsonObject { ["Enable"] = true };
            WriteAllTextSafe(pluginsJsonPath, obj.ToJsonString(PrettyJsonOptions) + Environment.NewLine, Utf8NoBom);
            Console.WriteLine("  configs\\plugins.json updated: EssenceDetector.Enable = true");
        }
    }

    private static int SimplifyJsonStringsRecursive(JsonNode? node, Func<string?, bool>? keyFilter = null, string? currentKey = null)
    {
        int count = 0;
        if (node is JsonObject obj)
        {
            foreach (var key in obj.Select(kv => kv.Key).ToList())
            {
                var child = obj[key];
                if (child is JsonValue jv && jv.TryGetValue<string>(out string? s) && s != null)
                {
                    if ((keyFilter == null || keyFilter(key)) && ZhConverter.HasCjk(s))
                    {
                        string conv = ZhConverter.ConvertText(s);
                        if (conv != s)
                        {
                            obj[key] = conv;
                            count++;
                        }
                    }
                }
                else
                {
                    count += SimplifyJsonStringsRecursive(child, keyFilter, key);
                }
            }
        }
        else if (node is JsonArray arr)
        {
            for (int i = 0; i < arr.Count; i++)
            {
                var item = arr[i];
                if (item is JsonValue jv && jv.TryGetValue<string>(out string? s) && s != null)
                {
                    if ((keyFilter == null || keyFilter(currentKey)) && ZhConverter.HasCjk(s))
                    {
                        string conv = ZhConverter.ConvertText(s);
                        if (conv != s)
                        {
                            arr[i] = conv;
                            count++;
                        }
                    }
                }
                else
                {
                    count += SimplifyJsonStringsRecursive(item, keyFilter, currentKey);
                }
            }
        }
        return count;
    }

    private static void ConvertDataJsonAndIniFiles(string rootDir)
    {
        Console.WriteLine("\n--- [3/5] Simplifying Plugin Data / Config / imgui.ini ---");

        // 1. Atlas maps.json and mapcontent.json: ONLY simplify values under "traditional chinese" (keep key name because Atlas.dll queries "traditional chinese" for both zh-CN and zh-Hant!)
        foreach (var rel in new[] { @"Plugins\Atlas\json\maps.json", @"Plugins\Atlas\json\mapcontent.json" })
        {
            string p = Path.Combine(rootDir, rel);
            if (!File.Exists(p)) continue;
            var root = JsonNode.Parse(File.ReadAllText(p, Encoding.UTF8))!.AsObject();
            int changed = 0;
            foreach (var entry in root)
            {
                var translates = entry.Value?["translates"] as JsonObject;
                if (translates == null) continue;
                var tcNode = translates["traditional chinese"];
                if (tcNode is JsonValue jv && jv.TryGetValue<string>(out string? s) && s != null)
                {
                    string conv = ZhConverter.ConvertText(s);
                    if (conv != s)
                    {
                        translates["traditional chinese"] = conv;
                        changed++;
                    }
                }
                else if (tcNode is JsonObject tcObj)
                {
                    changed += SimplifyJsonStringsRecursive(tcObj);
                }
            }
            WriteAllTextSafe(p, root.ToJsonString(PrettyJsonOptions) + Environment.NewLine, Utf8NoBom);
            Console.WriteLine($"  {rel}: simplified {changed} string(s) under translates[\"traditional chinese\"]");
        }

        // 2. CampaignHelper Data & config/guide-data JSONs
        foreach (var rel in new[]
        {
            @"Plugins\CampaignHelper\Data\areas.json",
            @"Plugins\CampaignHelper\Data\guide.json",
            @"Plugins\CampaignHelper\config\guide-data\areas.json",
            @"Plugins\CampaignHelper\config\guide-data\guide.json",
        })
        {
            string p = Path.Combine(rootDir, rel);
            if (!File.Exists(p)) continue;
            var node = JsonNode.Parse(File.ReadAllText(p, Encoding.UTF8))!;
            int changed = SimplifyJsonStringsRecursive(node);
            WriteAllTextSafe(p, node.ToJsonString(PrettyJsonOptions) + Environment.NewLine, Utf8NoBom);
            Console.WriteLine($"  {rel}: simplified {changed} string(s)");
        }

        // 3. FollowBuddy config
        {
            string p = Path.Combine(rootDir, @"Plugins\FollowBuddy\config\followbuddy.json");
            if (File.Exists(p))
            {
                var node = JsonNode.Parse(File.ReadAllText(p, Encoding.UTF8))!;
                int changed = SimplifyJsonStringsRecursive(node);
                WriteAllTextSafe(p, node.ToJsonString(PrettyJsonOptions) + Environment.NewLine, Utf8NoBom);
                Console.WriteLine($"  Plugins\\FollowBuddy\\config\\followbuddy.json: simplified {changed} string(s)");
            }
        }

        // 4. LootTracker active.json (only map Name fields)
        {
            string p = Path.Combine(rootDir, @"Plugins\LootTracker\config\active.json");
            if (File.Exists(p))
            {
                var node = JsonNode.Parse(File.ReadAllText(p, Encoding.UTF8))!;
                int changed = SimplifyJsonStringsRecursive(node, k => string.Equals(k, "Name", StringComparison.Ordinal));
                WriteAllTextSafe(p, node.ToJsonString(PrettyJsonOptions) + Environment.NewLine, Utf8NoBom);
                Console.WriteLine($"  Plugins\\LootTracker\\config\\active.json: simplified {changed} map name(s)");
            }
        }

        // 5. NPCShortcuts.npcs.json (JSONC with // comments: preserve comments, simplify string literals containing CJK)
        {
            string p = Path.Combine(rootDir, @"Plugins\NPCShortcuts\config\NPCShortcuts.npcs.json");
            if (File.Exists(p))
            {
                string raw = File.ReadAllText(p, Encoding.UTF8);
                int changed = 0;
                string updated = Regex.Replace(raw, "\"(?:[^\"\\\\]|\\\\.)*\"", m =>
                {
                    string token = m.Value;
                    if (!ZhConverter.HasCjk(token)) return token;
                    string inner = token[1..^1];
                    string conv = ZhConverter.ConvertText(inner);
                    if (conv != inner) changed++;
                    return "\"" + conv + "\"";
                });
                WriteAllTextSafe(p, updated, Utf8NoBom);
                Console.WriteLine($"  Plugins\\NPCShortcuts\\config\\NPCShortcuts.npcs.json: simplified {changed} string(s)");
            }
        }

        // 6. imgui.ini
        {
            string p = Path.Combine(rootDir, "imgui.ini");
            if (File.Exists(p))
            {
                string[] lines = File.ReadAllLines(p, Encoding.UTF8);
                int changed = 0;
                for (int i = 0; i < lines.Length; i++)
                {
                    if (ZhConverter.HasCjk(lines[i]))
                    {
                        string conv = ZhConverter.ConvertText(lines[i]);
                        if (conv != lines[i])
                        {
                            lines[i] = conv;
                            changed++;
                        }
                    }
                }
                WriteAllTextSafe(p, string.Join(Environment.NewLine, lines) + Environment.NewLine, Utf8NoBom);
                Console.WriteLine($"  imgui.ini: simplified {changed} line(s)");
            }
        }
    }

    private static void ConvertAllDllStrings(string rootDir)
    {
        Console.WriteLine("\n--- [4/5] Simplifying IL ldstr Strings in All DLLs ---");
        var dlls = EnumerateTargetDlls(rootDir);
        int modifiedDlls = 0;
        int totalStringsModified = 0;

        foreach (var dll in dlls)
        {
            string rel = Path.GetRelativePath(rootDir, dll);
            if (rel.Equals("GameHelper.App.dll", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine($"  [SKIP] {rel} (no CJK UI strings)");
                continue;
            }

            byte[] rawBytes = File.ReadAllBytes(dll);
            using var ms = new MemoryStream(rawBytes);
            var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(rootDir);
            string? dllDir = Path.GetDirectoryName(dll);
            if (!string.IsNullOrEmpty(dllDir)) resolver.AddSearchDirectory(dllDir);

            var readerParams = new ReaderParameters
            {
                AssemblyResolver = resolver,
                InMemory = true,
                ReadSymbols = false,
            };

            using var mod = ModuleDefinition.ReadModule(ms, readerParams);
            int changedCount = 0;

            foreach (var m in EnumerateAllMethods(mod))
            {
                foreach (var ins in m.Body.Instructions)
                {
                    if (ins.OpCode == OpCodes.Ldstr && ins.Operand is string s)
                    {
                        if (!ZhConverter.HasCjk(s)) continue;
                        string conv = ZhConverter.ConvertText(s, convertFontNames: true);
                        if (!string.Equals(conv, s, StringComparison.Ordinal))
                        {
                            ins.Operand = conv;
                            changedCount++;
                        }
                    }
                }
            }

            // Also simplify any CJK string in CustomAttributes
            foreach (var t in mod.GetTypes())
            {
                foreach (var ca in t.CustomAttributes)
                {
                    for (int i = 0; i < ca.ConstructorArguments.Count; i++)
                    {
                        var arg = ca.ConstructorArguments[i];
                        if (arg.Value is string sv && ZhConverter.HasCjk(sv))
                        {
                            string conv = ZhConverter.ConvertText(sv);
                            if (!string.Equals(conv, sv, StringComparison.Ordinal))
                            {
                                ca.ConstructorArguments[i] = new CustomAttributeArgument(arg.Type, conv);
                                changedCount++;
                            }
                        }
                    }
                }
            }

            if (changedCount == 0) continue;

            string tmpPath = dll + ".simplified.tmp";
            mod.Write(tmpPath, new WriterParameters { WriteSymbols = false });

            // Readback validation before replacing
            using (var verifyMod = ModuleDefinition.ReadModule(tmpPath))
            {
                int remTrad = 0;
                foreach (var m in EnumerateAllMethods(verifyMod))
                {
                    foreach (var ins in m.Body.Instructions)
                    {
                        if (ins.OpCode == OpCodes.Ldstr && ins.Operand is string vs && ZhConverter.HasCjk(vs) && ZhConverter.HasTraditionalChars(vs))
                            remTrad++;
                    }
                }
                if (remTrad > 0)
                    Console.WriteLine($"  [WARN] {rel}: {remTrad} residual Traditional strings after write");
            }

            MoveFileSafe(tmpPath, dll);
            modifiedDlls++;
            totalStringsModified += changedCount;
            Console.WriteLine($"  [OK] {rel}: simplified {changedCount} string(s)");
        }

        Console.WriteLine($"  Total DLLs modified: {modifiedDlls}, total IL strings simplified: {totalStringsModified}");
    }

    private static void CleanUpdateFileHashes(string rootDir)
    {
        Console.WriteLine("\n--- [5/5] Cleaning zh-Hant entries from update.file-hashes.json ---");
        string p = Path.Combine(rootDir, "update.file-hashes.json");
        if (!File.Exists(p)) return;
        var obj = JsonNode.Parse(File.ReadAllText(p, Encoding.UTF8))!.AsObject();
        var toRemove = obj.Where(kv => kv.Key.Contains("zh-Hant", StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key).ToList();
        foreach (var k in toRemove) obj.Remove(k);
        WriteAllTextSafe(p, obj.ToJsonString(PrettyJsonOptions) + Environment.NewLine, Utf8NoBom);
        Console.WriteLine($"  Removed {toRemove.Count} zh-Hant hash entries from update.file-hashes.json");
    }

    // ==================== CLEANUP ====================
    private static int RunCleanup(string rootDir)
    {
        Console.WriteLine($"=== CLEANUP TRADITIONAL CHINESE ARTIFACTS: {rootDir} ===");
        int deletedFiles = 0;
        int deletedDirs = 0;

        // 1. Delete all zh-Hant.json files
        foreach (var f in Directory.GetFiles(rootDir, "zh-Hant.json", SearchOption.AllDirectories).OrderBy(x => x))
        {
            if (IsInsideBackupDir(rootDir, f)) continue;
            DeleteFileSafe(f);
            deletedFiles++;
            Console.WriteLine($"  [DEL FILE] {Path.GetRelativePath(rootDir, f)}");
        }

        // 2. Delete root Traditional Chinese doc files
        foreach (var name in RootTradDocFiles)
        {
            string p = Path.Combine(rootDir, name);
            if (File.Exists(p))
            {
                DeleteFileSafe(p);
                deletedFiles++;
                Console.WriteLine($"  [DEL FILE] {name}");
            }
        }

        // 3. Delete LocalizationPatch directory (contains ZhHantPatcher.exe & Traditional dll-patches.json)
        string lpDir = Path.Combine(rootDir, "LocalizationPatch");
        if (Directory.Exists(lpDir))
        {
            Directory.Delete(lpDir, recursive: true);
            deletedDirs++;
            Console.WriteLine("  [DEL DIR ] LocalizationPatch");
        }

        // 4. Delete all Traditional Chinese backup directories
        foreach (var dir in Directory.GetDirectories(rootDir).OrderBy(x => x))
        {
            string name = Path.GetFileName(dir);
            if (BackupDirPrefixes.Any(pfx => name.StartsWith(pfx, StringComparison.OrdinalIgnoreCase)))
            {
                Directory.Delete(dir, recursive: true);
                deletedDirs++;
                Console.WriteLine($"  [DEL DIR ] {name}");
            }
        }

        Console.WriteLine($"=== CLEANUP DONE: deletedFiles={deletedFiles}, deletedDirs={deletedDirs} ===");
        return 0;
    }

    // ==================== VERIFY ====================
    private static int RunVerify(string rootDir)
    {
        Console.WriteLine($"=== VERIFY ZERO TRADITIONAL CHINESE ARTIFACTS: {rootDir} ===");
        int issues = 0;

        // 1. No zh-Hant.json files anywhere
        var leftoverHant = Directory.GetFiles(rootDir, "*zh-Hant*", SearchOption.AllDirectories);
        Console.WriteLine($"[CHECK 1] Leftover *zh-Hant* files: {leftoverHant.Length}");
        foreach (var f in leftoverHant)
        {
            Console.WriteLine($"  FAIL: {Path.GetRelativePath(rootDir, f)}");
            issues++;
        }

        // 2. No backup/doc/patch dirs
        var leftoverTradDirs = Directory.GetDirectories(rootDir)
            .Select(Path.GetFileName)
            .Where(n => n != null && (n == "LocalizationPatch" || BackupDirPrefixes.Any(p => n.StartsWith(p, StringComparison.OrdinalIgnoreCase)) || ZhConverter.HasTraditionalChars(n)))
            .ToList();
        Console.WriteLine($"[CHECK 2] Leftover Traditional/patch dirs: {leftoverTradDirs.Count}");
        foreach (var d in leftoverTradDirs)
        {
            Console.WriteLine($"  FAIL DIR: {d}");
            issues++;
        }
        foreach (var doc in RootTradDocFiles)
        {
            if (File.Exists(Path.Combine(rootDir, doc)))
            {
                Console.WriteLine($"  FAIL FILE: {doc}");
                issues++;
            }
        }

        // 3. Validate core_settings.json & plugins.json & EssenceDetector files
        Console.WriteLine("[CHECK 3] Core configs & EssenceDetector deployment:");
        {
            var cs = JsonNode.Parse(File.ReadAllText(Path.Combine(rootDir, "configs", "core_settings.json"), Encoding.UTF8))!.AsObject();
            int lang = cs["UiLanguage"]?.GetValue<int>() ?? -1;
            string font = cs["FontPathName"]?.GetValue<string>() ?? "";
            int flang = cs["FontLanguage"]?.GetValue<int>() ?? -1;
            Console.WriteLine($"  core_settings.json: UiLanguage={lang}, FontPathName={font}, FontLanguage={flang}");
            if (lang != 10 || !font.EndsWith("msyh.ttc", StringComparison.OrdinalIgnoreCase) || flang != 2)
            {
                Console.WriteLine("  FAIL: core_settings.json values unexpected");
                issues++;
            }

            var pj = JsonNode.Parse(File.ReadAllText(Path.Combine(rootDir, "configs", "plugins.json"), Encoding.UTF8))!.AsObject();
            bool edEnabled = pj["EssenceDetector"]?["Enable"]?.GetValue<bool>() ?? false;
            Console.WriteLine($"  plugins.json: EssenceDetector.Enable={edEnabled}");
            if (!edEnabled) issues++;

            string edDll = Path.Combine(rootDir, "Plugins", "EssenceDetector", "EssenceDetector.dll");
            string edCn = Path.Combine(rootDir, "Plugins", "EssenceDetector", "Localization", "zh-CN.json");
            string edTsv = Path.Combine(rootDir, "Plugins", "EssenceDetector", "beast_spirit.tsv");
            Console.WriteLine($"  EssenceDetector files: dll={File.Exists(edDll)}, zh-CN={File.Exists(edCn)}, tsv={File.Exists(edTsv)}");
            if (!File.Exists(edDll) || !File.Exists(edCn) || !File.Exists(edTsv)) issues++;
        }

        // 4. Validate ALL JSON/TXT/INI files (excluding non-Chinese locale files like ja-JP.json & licenses)
        Console.WriteLine("[CHECK 4] All text/JSON/INI files (JSON syntax + 0 Traditional Chinese):");
        string[] exts = [".json", ".txt", ".ini", ".cfg", ".tsv"];
        int checkedTextFiles = 0;
        var jsonDocOpts = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        foreach (var file in Directory.GetFiles(rootDir, "*.*", SearchOption.AllDirectories).OrderBy(f => f))
        {
            string rel = Path.GetRelativePath(rootDir, file);
            if (rel.StartsWith("licenses\\", StringComparison.OrdinalIgnoreCase)) continue;
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (!exts.Contains(ext)) continue;

            string fname = Path.GetFileName(file);
            if ((rel.StartsWith("Localization\\", StringComparison.OrdinalIgnoreCase) ||
                 rel.Contains("\\Localization\\", StringComparison.OrdinalIgnoreCase)) &&
                !fname.Equals("zh-CN.json", StringComparison.OrdinalIgnoreCase))
                continue;

            checkedTextFiles++;
            string content = File.ReadAllText(file, Encoding.UTF8);

            // Parse check for .json files
            if (ext == ".json")
            {
                try
                {
                    using var _ = JsonDocument.Parse(content, jsonDocOpts);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"  FAIL JSON PARSE: {rel} -> {ex.Message}");
                    issues++;
                }
            }

            // For maps.json / mapcontent.json, skip Japanese/Korean/etc. nodes and ONLY check "traditional chinese" nodes!
            if (rel.Equals(@"Plugins\Atlas\json\maps.json", StringComparison.OrdinalIgnoreCase) ||
                rel.Equals(@"Plugins\Atlas\json\mapcontent.json", StringComparison.OrdinalIgnoreCase))
            {
                var root = JsonNode.Parse(content)!.AsObject();
                int atlasTrad = 0;
                foreach (var kv in root)
                {
                    var tc = kv.Value?["translates"]?["traditional chinese"];
                    string tcStr = tc?.ToJsonString() ?? "";
                    if (ZhConverter.HasTraditionalChars(tcStr)) atlasTrad++;
                }
                if (atlasTrad > 0)
                {
                    Console.WriteLine($"  FAIL ATLAS TRAD: {rel} has {atlasTrad} Traditional entries under translates['traditional chinese']");
                    issues++;
                }
                continue;
            }

            if (ZhConverter.HasTraditionalChars(content))
            {
                var diffs = ZhConverter.DiffTraditionalChars(content).Select(d => $"{d.From}->{d.To}").Distinct().Take(12);
                Console.WriteLine($"  FAIL TRAD TEXT: {rel} diffs=[{string.Join(", ", diffs)}]");
                issues++;
            }
            if (content.Contains("msjh.ttc", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine($"  FAIL MSJH REF: {rel}");
                issues++;
            }
        }
        Console.WriteLine($"  Checked {checkedTextFiles} text/JSON/INI files.");

        // 5. Validate ALL DLLs with Mono.Cecil + System.Reflection.Metadata (0 corrupt metadata, 0 Traditional Chinese CJK ldstr)
        Console.WriteLine("[CHECK 5] All DLLs (PE/Metadata validity + 0 Traditional Chinese ldstr):");
        var dlls = EnumerateTargetDlls(rootDir);
        int checkedDlls = 0;
        foreach (var dll in dlls)
        {
            checkedDlls++;
            string rel = Path.GetRelativePath(rootDir, dll);
            try
            {
                using (var fs = File.OpenRead(dll))
                using (var pe = new PEReader(fs))
                {
                    var mr = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
                    _ = mr.GetAssemblyDefinition().Name;
                }

                using var mod = ModuleDefinition.ReadModule(dll);
                int tradCount = 0;
                var badSamples = new List<string>();
                foreach (var m in EnumerateAllMethods(mod))
                {
                    foreach (var ins in m.Body.Instructions)
                    {
                        if (ins.OpCode == OpCodes.Ldstr && ins.Operand is string s && ZhConverter.HasCjk(s) && ZhConverter.HasTraditionalChars(s))
                        {
                            tradCount++;
                            if (badSamples.Count < 5)
                            {
                                var diffs = ZhConverter.DiffTraditionalChars(s).Select(d => $"{d.From}->{d.To}").Distinct();
                                badSamples.Add($"[{m.DeclaringType.Name}.{m.Name}] \"{s}\" ({string.Join(",", diffs)})");
                            }
                        }
                    }
                }
                if (tradCount > 0)
                {
                    Console.WriteLine($"  FAIL DLL TRAD: {rel} has {tradCount} Traditional string(s):");
                    foreach (var bs in badSamples) Console.WriteLine($"    {bs}");
                    issues++;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  FAIL DLL LOAD: {rel} -> {ex.Message}");
                issues++;
            }
        }
        Console.WriteLine($"  Checked {checkedDlls} DLLs.");
        Console.WriteLine($"=== VERIFY RESULT: {(issues == 0 ? "PASS (0 issues)" : $"FAIL ({issues} issue(s))")} ===");
        return issues == 0 ? 0 : 3;
    }

    // ==================== AUDIT / PROBE ====================
    private static int RunAudit(string rootDir)
    {
        Console.WriteLine($"=== AUDIT ROOT: {rootDir} ===");
        foreach (var dll in EnumerateTargetDlls(rootDir))
        {
            using var mod = ModuleDefinition.ReadModule(dll);
            int cjk = 0, trad = 0;
            foreach (var m in EnumerateAllMethods(mod))
                foreach (var ins in m.Body.Instructions)
                    if (ins.OpCode == OpCodes.Ldstr && ins.Operand is string s && ZhConverter.HasCjk(s))
                    {
                        cjk++;
                        if (ZhConverter.HasTraditionalChars(s)) trad++;
                    }
            if (cjk > 0)
                Console.WriteLine($"  {Path.GetRelativePath(rootDir, dll)}: CJK={cjk}, Trad={trad}");
        }
        return 0;
    }

    private static int RunProbe(string rootDir)
    {
        string ll = Path.Combine(rootDir, "Plugins", "LootLedger", "LootLedger.dll");
        using var mod = ModuleDefinition.ReadModule(ll);
        int cjk = 0, trad = 0;
        foreach (var m in EnumerateAllMethods(mod))
            foreach (var ins in m.Body.Instructions)
                if (ins.OpCode == OpCodes.Ldstr && ins.Operand is string s && ZhConverter.HasCjk(s))
                {
                    cjk++;
                    if (ZhConverter.HasTraditionalChars(s)) trad++;
                }
        Console.WriteLine($"LootLedger.dll: CJK={cjk}, Trad={trad}");
        return 0;
    }
}
