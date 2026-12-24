import AppKit
import ApplicationServices
import Carbon

/// «Охранник»: можно ли сейчас автопереключать.
enum ContextGuard {
    /// Мак закрыл клавиатуру от всех программ (активно поле пароля где-то в системе).
    static var secureInputActive: Bool { IsSecureEventInputEnabled() }

    static var spotlightIsFrontmost: Bool {
        NSWorkspace.shared.frontmostApplication?.bundleIdentifier == "com.apple.Spotlight"
    }

    /// Проверяем поле один раз для всех правок на лету.
    static func allowed(store: SettingsStore, liveEnabled: Bool) -> (autoSwitch: Bool, typography: Bool) {
        let id = NSWorkspace.shared.frontmostApplication?.bundleIdentifier ?? ""
        let autoApp = store.autoSwitchEnabled && !store.excludedBundleIDs.contains(id)
        let typoApp = liveEnabled && id != "com.apple.Spotlight"
            && !store.typographyExcludedBundleIDs.contains(id) && !id.hasPrefix("com.jetbrains.")
        guard (autoApp || typoApp), !secureInputActive else { return (false, false) }
        guard let element = focusedElement() else { return (autoApp, typoApp) }
        guard fieldAllowed(element) else { return (false, false) }
        return (autoApp, typoApp && !belongsToSpotlight(element))
    }

    static func belongsToSpotlight(_ element: AXUIElement) -> Bool {
        var pid: pid_t = 0
        guard AXUIElementGetPid(element, &pid) == .success else { return false }
        return NSRunningApplication(processIdentifier: pid)?.bundleIdentifier == "com.apple.Spotlight"
    }

    private static func fieldAllowed(_ element: AXUIElement) -> Bool {
        var values: CFArray?
        guard AXUIElementCopyMultipleAttributeValues(
            element, [kAXSubroleAttribute, kAXRoleDescriptionAttribute] as CFArray, [], &values
        ) == .success, let attributes = values as? [Any], attributes.count == 2 else { return true }
        if (attributes[0] as? String) == kAXSecureTextFieldSubrole { return false }
        guard let description = (attributes[1] as? String)?.lowercased() else { return true }
        return !["mail", "почт", "телефон", "phone", "url", "парол", "password"].contains(where: description.contains)
    }

    /// Поле, где сейчас курсор. Chrome не отвечает на вопрос, заданный всей системе, —
    /// тогда спрашиваем у активного приложения напрямую.
    static func focusedElement() -> AXUIElement? {
        if let element = focused(in: AXUIElementCreateSystemWide()) { return element }
        guard let pid = NSWorkspace.shared.frontmostApplication?.processIdentifier else { return nil }
        return focused(in: AXUIElementCreateApplication(pid))
    }

    /// Если приложение подвисло, не ждём его дольше 50 мс — иначе встанет клавиатура всей системы.
    static let axTimeout: Float = 0.05

    private static func focused(in root: AXUIElement) -> AXUIElement? {
        AXUIElementSetMessagingTimeout(root, axTimeout)
        var focused: CFTypeRef?
        guard AXUIElementCopyAttributeValue(root, kAXFocusedUIElementAttribute as CFString, &focused) == .success,
              let focused else { return nil }
        let element = focused as! AXUIElement
        AXUIElementSetMessagingTimeout(element, axTimeout)
        return element
    }

    private static func string(_ element: AXUIElement, _ attribute: String) -> String? {
        var value: CFTypeRef?
        guard AXUIElementCopyAttributeValue(element, attribute as CFString, &value) == .success else { return nil }
        return value as? String
    }

    /// Текст однострочного поля в фокусе (AXTextField) — для поля цвета Фигмы. nil — не поле или приложение не говорит.
    static func singleLineFieldValue() -> String? {
        guard let element = focusedElement(), string(element, kAXRoleAttribute) == kAXTextFieldRole else { return nil }
        return string(element, kAXValueAttribute)
    }

    /// Символ сразу перед курсором в поле, где печатают. nil — курсор в начале, есть выделение или приложение не говорит.
    /// Нужен кавычке после клика: за словом она закрывается, за пробелом — открывается.
    static func charBeforeCaret() -> Character? {
        guard let element = focusedElement() else { return nil }
        var rangeValue: CFTypeRef?
        guard AXUIElementCopyAttributeValue(element, kAXSelectedTextRangeAttribute as CFString, &rangeValue) == .success,
              let rangeValue, CFGetTypeID(rangeValue) == AXValueGetTypeID() else { return nil }
        var range = CFRange()
        guard AXValueGetValue(rangeValue as! AXValue, .cfRange, &range), range.length == 0 else { return nil }
        guard range.location > 0 else { return "\n" }   // начало поля — как начало строки
        var before = CFRange(location: range.location - 1, length: 1)
        guard let param = AXValueCreate(.cfRange, &before) else { return nil }
        var text: CFTypeRef?
        guard AXUIElementCopyParameterizedAttributeValue(element, kAXStringForRangeParameterizedAttribute as CFString,
                                                         param, &text) == .success,
              let char = (text as? String)?.last else { return nil }
        return char
    }

    /// Заголовок активного окна переднего приложения (в Фигме — имя открытого файла).
    static func frontWindowTitle() -> String? {
        guard let pid = NSWorkspace.shared.frontmostApplication?.processIdentifier else { return nil }
        let app = AXUIElementCreateApplication(pid)
        AXUIElementSetMessagingTimeout(app, axTimeout)
        var window: CFTypeRef?
        guard AXUIElementCopyAttributeValue(app, kAXFocusedWindowAttribute as CFString, &window) == .success,
              let window else { return nil }
        return string(window as! AXUIElement, kAXTitleAttribute)
    }

    /// Курсор в изменяемом текстовом поле (в Фигме: текст слоя, имя слоя, поле свойств) —
    /// значит, это редактирование текста, а не выделенные слои.
    static func focusIsEditableText() -> Bool {
        guard let element = focusedElement() else { return false }
        return isEditableText(element)
    }

    static func isEditableText(_ element: AXUIElement) -> Bool {
        let role = string(element, kAXRoleAttribute)
        guard role == kAXTextFieldRole || role == kAXTextAreaRole || role == kAXComboBoxRole else { return false }
        var settable: DarwinBoolean = false
        AXUIElementIsAttributeSettable(element, kAXValueAttribute as CFString, &settable)
        return settable.boolValue
    }

}
