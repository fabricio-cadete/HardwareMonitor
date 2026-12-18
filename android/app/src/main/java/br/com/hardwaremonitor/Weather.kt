package br.com.hardwaremonitor

import android.Manifest
import android.content.Context
import android.content.pm.PackageManager
import android.location.Geocoder
import android.location.Location
import android.location.LocationManager
import android.os.CancellationSignal
import android.os.SystemClock
import androidx.core.location.LocationManagerCompat
import java.io.IOException
import java.net.URL
import java.util.Locale
import javax.net.ssl.HttpsURLConnection
import kotlin.coroutines.resume
import kotlin.math.roundToInt
import kotlinx.coroutines.*
import org.json.JSONException
import org.json.JSONObject

enum class Sky(val label: String) {
    SUN("Ensolarado"), MOON("Céu limpo"), PARTIAL("Parcialmente nublado"), CLOUD("Nublado"),
    FOG("Neblina"), DRIZZLE("Garoa"), RAIN("Chuva"), SNOW("Neve"), STORM("Trovoadas"), UNKNOWN("Tempo local");

    companion object {
        fun from(code: Int, day: Boolean) = when (code) {
            0, 1 -> if (day) SUN else MOON
            2 -> PARTIAL
            3 -> CLOUD
            45, 48 -> FOG
            51, 53, 55, 56, 57 -> DRIZZLE
            61, 63, 65, 66, 67, 80, 81, 82 -> RAIN
            71, 73, 75, 77, 85, 86 -> SNOW
            95, 96, 99 -> STORM
            else -> UNKNOWN
        }
    }
}

data class Weather(val city: String?, val degrees: Int, val sky: Sky, val day: Boolean) {
    companion object {
        fun parse(city: String?, json: String): Weather {
            val current = JSONObject(json).getJSONObject("current")
            val day = current.getInt("is_day") == 1
            val temperature = current.getDouble("temperature_2m")
            if (!temperature.isFinite()) throw JSONException("Temperatura inválida")
            return Weather(city, temperature.roundToInt(), Sky.from(current.getInt("weather_code"), day), day)
        }
    }
}

sealed interface WeatherState {
    data object Loading : WeatherState
    data object Disabled : WeatherState
    data object NoLocation : WeatherState
    data object Offline : WeatherState
    data class Ready(val weather: Weather) : WeatherState
}

internal const val LOCATION = Manifest.permission.ACCESS_COARSE_LOCATION

internal class LocalWeather(private val context: Context) {
    private val manager = context.getSystemService(LocationManager::class.java)

    suspend fun load(): WeatherState = withContext(Dispatchers.IO) {
        if (context.checkSelfPermission(LOCATION) != PackageManager.PERMISSION_GRANTED ||
            !LocationManagerCompat.isLocationEnabled(manager)) return@withContext WeatherState.Disabled
        try {
            val location = locate() ?: return@withContext WeatherState.NoLocation
            val lat = location.latitude
            val lon = location.longitude
            val city = city(lat, lon)
            val query = "latitude=%.2f&longitude=%.2f".format(Locale.US, lat, lon)
            val url = URL("https://api.open-meteo.com/v1/forecast?$query&current=temperature_2m,weather_code,is_day")
            val connection = url.openConnection() as HttpsURLConnection
            try {
                connection.instanceFollowRedirects = false
                connection.connectTimeout = 6000
                connection.readTimeout = 8000
                val json = connection.inputStream.bufferedReader().use { it.readText() }
                WeatherState.Ready(Weather.parse(city, json))
            } finally {
                connection.disconnect()
            }
        } catch (_: SecurityException) {
            WeatherState.Disabled
        } catch (_: IOException) {
            WeatherState.Offline
        } catch (_: JSONException) {
            WeatherState.Offline
        }
    }

    @Suppress("MissingPermission")
    private suspend fun locate(): Location? {
        val providers = manager.getProviders(true)
        val cached = providers.mapNotNull { manager.getLastKnownLocation(it) }
            .maxByOrNull { it.elapsedRealtimeNanos }
        fun ageMinutes(point: Location) =
            (SystemClock.elapsedRealtimeNanos() - point.elapsedRealtimeNanos) / 60_000_000_000L
        if (cached != null && ageMinutes(cached) < 10) return cached
        for (provider in listOf("fused", LocationManager.NETWORK_PROVIDER).filter { it in providers }) {
            val current = withTimeoutOrNull(10000) {
                suspendCancellableCoroutine<Location?> { continuation ->
                    val cancel = CancellationSignal()
                    continuation.invokeOnCancellation { cancel.cancel() }
                    LocationManagerCompat.getCurrentLocation(manager, provider, cancel,
                        { task -> task.run() }) { continuation.resume(it) }
                }
            }
            if (current != null) return current
        }
        return cached?.takeIf { ageMinutes(it) < 60 }
    }

    // The synchronous geocoder runs only on the IO dispatcher, including on Android 8–12.
    @Suppress("DEPRECATION")
    private fun city(lat: Double, lon: Double): String? = try {
        Geocoder(context, Locale.forLanguageTag("pt-BR")).getFromLocation(lat, lon, 1)
            ?.firstOrNull()?.let { address ->
                // Brazilian addresses often return the municipality in subAdminArea.
                val names = if (address.countryCode == "BR") listOf(address.subAdminArea, address.locality)
                    else listOf(address.locality, address.subAdminArea)
                names.firstOrNull { !it.isNullOrBlank() }
            }
    } catch (_: IOException) { null }
}
