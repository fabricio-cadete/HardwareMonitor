package br.com.hardwaremonitor

import org.junit.Assert.*
import org.junit.Test

class QuickTest {
    @Test fun independentStates() {
        val sample = Telemetry.parse("""{"hardware":{"cpu":{}},"controls":{
            "system":{"percent":48,"muted":false},"discord":{"mute":true,"deaf":false}}}""")
        assertEquals(Controls(SystemSound(48,false), DiscordVoice(true,false)), sample.controls)
        assertArrayEquals(byteArrayOf(81,77,1), Quick.DISCORD_MIC.packet(1))
        assertArrayEquals(byteArrayOf(81,68,0), Quick.DISCORD_DEAF.packet(0))
        assertArrayEquals(byteArrayOf(81,83,1), Quick.SYSTEM_MUTE.packet(1))
        assertArrayEquals(byteArrayOf(81,86,100), Quick.SYSTEM_VOLUME.packet(100))
    }

    @Test(expected = IllegalArgumentException::class)
    fun rejectsInvalidMute() { Quick.SYSTEM_MUTE.packet(2) }
}
