package br.com.hardwaremonitor

import org.junit.Assert.*
import org.junit.Test

class TelemetryTest {
    @Test fun missingDataIsNotZero() {
        val sample = Telemetry.parse("""{"hardware":{"cpu":{"usage":null},"gpu":null},"media":null}""")
        assertNull(sample.cpu.usage)
        assertNull(sample.gpu.temperature)
        assertNull(sample.memory)
        assertNull(sample.track)
        assertFalse(sample.rejected)
    }

    @Test fun parsesWindowsFrame() {
        val sample = Telemetry.parse("""{
            "hardware":{"cpu":{"usage":12.5},"ram":{"usedBytes":8589934592,"totalBytes":17179869184},
            "gpu":{"temperatureC":55,"watts":32.5},"network":{"downloadBps":10,"uploadBps":0}},
            "media":{"title":"Teste","artist":"","playing":true,
            "canToggle":true,"canPrevious":false,"canNext":true},"commandOk":false
        }""")
        assertEquals(50f, sample.memory)
        assertEquals(55f, sample.gpu.temperature)
        assertEquals(0L, sample.upload)
        assertEquals(true, sample.track?.canToggle)
        assertTrue(sample.rejected)
    }
}
