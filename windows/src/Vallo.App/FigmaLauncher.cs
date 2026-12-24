using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Vallo.Core;
using static Vallo.App.Native;

namespace Vallo.App;

/// Запускает импортированный плагин в настольной Фигме через её меню действий.
sealed class FigmaLauncher(FigmaBridge bridge, FigmaController controller, InputSender sender,
    Func<nint, int, bool> isCurrent, Action showHint)
{
    const string PluginName = "Vallo Typograph";
    const ushort VK_CONTROL = 0x11, VK_K = 0x4B, VK_RETURN = 0x0D;
    int launching;

    public static bool IsFigmaExecutable(string exe) => exe.Equals("figma.exe", StringComparison.OrdinalIgnoreCase);

    public static unsafe bool IsFigmaWindow(nint window)
    {
        if (window == 0) return false;
        uint pid;
        if (GetWindowThreadProcessId(window, &pid) == 0) return false;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return IsFigmaExecutable(process.ProcessName + ".exe");
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    // Accessibility и ожидание поиска — на своём задании, вне перехвата и очереди ввода.
    public void Start(nint window, int generation, Action formatSelection)
    {
        if (Interlocked.CompareExchange(ref launching, 1, 0) != 0) return;
        _ = Task.Run(async () =>
        {
            try { await Run(window, generation, formatSelection).ConfigureAwait(false); }
            catch (Exception e)
            {
                DebugLog.Shared.Write(() => $"figma: запуск — {e.GetType().Name}");
                if (isCurrent(window, generation) && IsFigmaWindow(window)) showHint();
            }
            finally { Volatile.Write(ref launching, 0); }
        });
    }

    async Task Run(nint window, int generation, Action formatSelection)
    {
        if (!isCurrent(window, generation) || !IsFigmaWindow(window)) return;
        var focused = AutomationElement.FocusedElement;
        if (!isCurrent(window, generation)) return;
        if (IsTextInput(focused))
        {
            formatSelection();
            return;
        }

        if (controller.IsRunning) return;
        var title = WindowTitle(window);
        const string suffix = " - Figma";
        var file = bridge.ConnectedFiles.FirstOrDefault(name => name == title || name + suffix == title ||
            name + " — Figma" == title || name + " – Figma" == title);
        if (!isCurrent(window, generation)) return;
        if (file is not null && controller.SendPress(file)) return;

        if (!CanSend(window, generation)) return;
        if (!sender.Shortcut(VK_CONTROL, VK_K))
        {
            showHint();
            return;
        }

        // Не вводим имя, пока меню действий действительно не сфокусировало новое поле поиска.
        var search = await WaitForSearch(window, generation, focused).ConfigureAwait(false);
        if (!CanSend(window, generation)) return;
        if (search is null || !sender.Perform([new EngineAction.Insert(PluginName)]))
        {
            showHint();
            return;
        }

        await Task.Delay(350).ConfigureAwait(false);
        if (!isCurrent(window, generation)) return;
        var stillSearching = search.Equals(AutomationElement.FocusedElement)
            && search.TryGetCurrentPattern(ValuePattern.Pattern, out var value)
            && ((ValuePattern)value).Current.Value == PluginName;
        if (!CanSend(window, generation)) return;
        var before = controller.FreshConnections;
        if (!stillSearching || !sender.Perform([new EngineAction.PressKey(VK_RETURN)]))
        {
            showHint();
            return;
        }

        for (var attempt = 0; attempt < 20; attempt++)
        {
            await Task.Delay(250).ConfigureAwait(false);
            if (controller.FreshConnections != before || !isCurrent(window, generation)) return;
        }
        showHint();
    }

    async Task<AutomationElement?> WaitForSearch(nint window, int generation, AutomationElement? previous)
    {
        for (var attempt = 0; attempt < 15; attempt++)
        {
            await Task.Delay(50).ConfigureAwait(false);
            if (!isCurrent(window, generation)) return null;
            var focused = AutomationElement.FocusedElement;
            if (focused is not null && !focused.Equals(previous) &&
                focused.TryGetCurrentPattern(ValuePattern.Pattern, out var value) &&
                !((ValuePattern)value).Current.IsReadOnly && ((ValuePattern)value).Current.Value.Length == 0 &&
                IsTextInput(focused))
                return focused;
        }
        return null;
    }

    static bool IsTextInput(AutomationElement? element)
    {
        if (element is null) return false;
        var type = element.Current.ControlType;
        return type == ControlType.Edit ||
            (type == ControlType.Document && element.TryGetCurrentPattern(ValuePattern.Pattern, out var value) &&
             !((ValuePattern)value).Current.IsReadOnly);
    }

    bool CanSend(nint window, int generation) => isCurrent(window, generation)
        && GetAsyncKeyState(VK_CONTROL) >= 0 && GetAsyncKeyState(0x10) >= 0
        && GetAsyncKeyState(0x12) >= 0 && GetAsyncKeyState(0x5B) >= 0 && GetAsyncKeyState(0x5C) >= 0;

    static unsafe string WindowTitle(nint window)
    {
        const int capacity = 1024;
        var text = stackalloc char[capacity];
        return new string(text, 0, GetWindowText(window, text, capacity));
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowTextW", ExactSpelling = true)]
    static extern unsafe int GetWindowText(nint window, char* text, int capacity);
}
