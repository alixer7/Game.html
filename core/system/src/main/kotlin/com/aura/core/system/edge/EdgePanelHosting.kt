package com.aura.core.system.edge

/** Where the edge panel runs, as decided from its switch and the access Aura has. */
enum class EdgePanelHosting {
    /** Switched off. */
    Off,
    /** In Aura's accessibility service: no notification and no "Display over other apps" needed. */
    Accessibility,
    /** As an app overlay ("Display over other apps"), with a quiet notification while it is on. */
    Overlay,
    /** Switched on, but Aura has neither its accessibility service nor "Display over other apps". */
    NeedsPermission,
}
