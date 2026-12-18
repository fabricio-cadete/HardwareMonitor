package br.com.hardwaremonitor

import org.junit.Assert.*
import org.junit.Test

class WeatherVolumeTest {
    @Test fun parsesCurrentNight() {
        val json = """{"current":{"temperature_2m":20.6,"weather_code":0,"is_day":0}}"""
        assertEquals(Weather("Curitiba", 21, Sky.MOON, false), Weather.parse("Curitiba", json))
    }

    @Test fun choosesWeatherIcons() {
        listOf(1 to Sky.SUN, 2 to Sky.PARTIAL, 3 to Sky.CLOUD, 45 to Sky.FOG,
            55 to Sky.DRIZZLE, 63 to Sky.RAIN, 85 to Sky.SNOW, 99 to Sky.STORM, -1 to Sky.UNKNOWN)
            .forEach { (code, icon) -> assertEquals(icon, Sky.from(code, true)) }
    }

    @Test fun sessionAndLevelUseNetworkOrder() {
        val frame = """{"hardware":{"cpu":{}},"media":{"title":"Teste","artist":"","playing":true,
            "canToggle":true,"canPrevious":false,"canNext":true,"volume":{"session":16909060,"percent":34}}}"""
        val volume = Telemetry.parse(frame).track!!.volume!!
        assertArrayEquals(byteArrayOf(86,1,2,3,4,34), volumeCommand(volume))
    }

    @Test(expected = IllegalArgumentException::class)
    fun preventsOverflow() { volumeCommand(Volume(5, 101)) }
}
