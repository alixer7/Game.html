package com.aura.app.comms

import android.content.Intent
import android.net.Uri
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import kotlin.test.assertEquals
import kotlin.test.assertNull

/** Intents from other apps and from Aura's notifications become comms navigation arguments. */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
@GraphicsMode(GraphicsMode.Mode.NATIVE) // one Robolectric sandbox per test JVM: every test here uses native graphics
class CommsIntentsTest {
    private fun arg(action: String, data: String? = null, extras: Intent.() -> Unit = {}) =
        CommsIntents.argument(Intent(action).apply { data?.let { setData(Uri.parse(it)) }; extras() })

    @Test fun dialAndTelOpenTheDialPad() {
        assertEquals("dialer:", arg(Intent.ACTION_DIAL))
        assertEquals("dialer:+15550100", arg(Intent.ACTION_DIAL, "tel:+15550100"))
        assertEquals("dialer:+1 555 0100", arg(Intent.ACTION_VIEW, "tel:%2B1%20555%200100"))
        assertEquals("dialer:*#06#", arg(Intent.ACTION_DIAL, "tel:" + Uri.encode("*#06#")))
    }

    @Test fun messageLinksOpenTheConversationWithTheBody() {
        assertEquals("messages:5550100", arg(Intent.ACTION_SENDTO, "smsto:5550100"))
        assertEquals("messages:5550100|See you at 8", arg(Intent.ACTION_SENDTO, "sms:5550100?body=See%20you%20at%208"))
        assertEquals("messages:5550100,5550111|Hi", arg(Intent.ACTION_SENDTO, "smsto:5550100;5550111") { putExtra("sms_body", "Hi") })
        assertEquals("messages:+15550100|مرحبا", arg(Intent.ACTION_VIEW, "mmsto:+15550100") { putExtra(Intent.EXTRA_TEXT, "مرحبا") })
        assertEquals("messages:", arg(Intent.ACTION_SENDTO, "sms:"))
    }

    @Test fun aurasOwnArgumentWinsAndOtherIntentsAreIgnored() {
        assertEquals("thread:12", arg(Intent.ACTION_VIEW, "aura-thread://12") { putExtra(CommsIntents.EXTRA_ARGUMENT, "thread:12") })
        assertNull(arg(Intent.ACTION_VIEW, "mailto:someone@example.com"))
        assertNull(arg(Intent.ACTION_MAIN))
    }
}
