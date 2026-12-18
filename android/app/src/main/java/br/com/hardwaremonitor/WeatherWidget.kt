package br.com.hardwaremonitor

import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.provider.Settings
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.*
import androidx.compose.ui.graphics.drawscope.rotate
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.repeatOnLifecycle
import kotlinx.coroutines.delay

@Composable
internal fun WeatherWidget() {
    val context = LocalContext.current
    val lifecycle = LocalLifecycleOwner.current.lifecycle
    var refresh by remember { mutableIntStateOf(0) }
    var denied by remember { mutableStateOf(false) }
    val launcher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) {
        denied = !it
        refresh++
    }
    val state by produceState<WeatherState>(WeatherState.Loading, refresh, lifecycle) {
        val weather = LocalWeather(context.applicationContext)
        lifecycle.repeatOnLifecycle(Lifecycle.State.RESUMED) {
            value = WeatherState.Loading
            while (true) {
                value = weather.load()
                delay(if (value is WeatherState.Ready) 900_000L else 60_000L)
            }
        }
    }
    val permissions = context.checkSelfPermission(LOCATION) == PackageManager.PERMISSION_GRANTED
    val forecast = (state as? WeatherState.Ready)?.weather
    if (forecast != null) {
        val uri = LocalUriHandler.current
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(14.dp)) {
            WeatherIcon(forecast.sky, forecast.day)
            Column(Modifier.weight(1f, fill = false)) {
                Text(forecast.city ?: "Local atual", color = Snow, fontSize = 20.sp,
                    maxLines = 1, overflow = TextOverflow.Ellipsis, fontWeight = FontWeight.Medium)
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(forecast.sky.label, color = Muted, fontSize = 14.sp, maxLines = 1,
                        modifier = Modifier.weight(1f, fill = false), overflow = TextOverflow.Ellipsis)
                    Text("  ·  ", color = Muted)
                    Text("Open-Meteo", color = Muted, fontSize = 12.sp,
                        modifier = Modifier.clickable { uri.openUri("https://open-meteo.com/") })
                }
            }
            Text("${forecast.degrees} °C", color = Accent, fontSize = 34.sp)
        }
    } else if (state == WeatherState.Loading) {
        Text("Consultando o tempo…", color = Muted)
    } else {
        val disabled = state == WeatherState.Disabled
        val message = when {
            !permissions && denied -> "Permitir localização nos ajustes"
            !permissions -> "Ativar clima local"
            disabled -> "Ativar localização do tablet"
            state == WeatherState.NoLocation -> "Sem localização · Tentar novamente"
            else -> "Clima indisponível · Tentar novamente"
        }
        Column(Modifier.clip(RoundedCornerShape(14.dp)).clickable {
            when {
                !permissions && denied -> context.startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS,
                    Uri.parse("package:${context.packageName}")))
                !permissions -> launcher.launch(LOCATION)
                disabled -> context.startActivity(Intent(Settings.ACTION_LOCATION_SOURCE_SETTINGS))
                else -> refresh++
            }
        }.padding(8.dp), horizontalAlignment = Alignment.CenterHorizontally) {
            Text(message, color = Accent, fontSize = 17.sp)
            if (!permissions) Text("Localização aproximada · Open-Meteo", color = Muted, fontSize = 13.sp)
        }
    }
}

@Composable
private fun WeatherIcon(sky: Sky, day: Boolean) {
    Canvas(Modifier.size(48.dp)) {
        val u = size.width / 48f
        fun point(x: Int, y: Int) = Offset(x*u, y*u)
        val sun = Color(0xFFFFCB65)
        val rain = Color(0xFF84C7FF)
        val cloud = Color(0xFFD7E7F4)
        val partial = sky == Sky.PARTIAL
        if (sky == Sky.SUN || sky == Sky.MOON || partial) {
            val center = if (partial) point(17, 17) else point(24, 24)
            val radius = if (partial) 9*u else 13*u
            if (day) {
                drawCircle(sun, radius, center)
                for (i in 0..7) rotate(i * 45f, center) {
                    drawLine(sun, center - Offset(0f, radius*1.35f), center - Offset(0f, radius*1.65f),
                        2.6f*u, StrokeCap.Round)
                }
            } else {
                drawCircle(cloud, radius*1.25f, center)
                drawCircle(Ink, radius*1.15f, center + Offset(radius*.52f, -radius*.46f))
            }
            if (!partial) return@Canvas
        }
        val y = if (partial || sky == Sky.CLOUD) 31 else 23
        drawCircle(cloud, 9*u, point(12, y))
        drawCircle(cloud, 13*u, point(24, y-5))
        drawCircle(cloud, 9*u, point(36, y))
        drawRect(cloud, point(12, y), androidx.compose.ui.geometry.Size(24*u, 9*u))
        when (sky) {
            Sky.FOG -> for (line in listOf(37, 43))
                drawLine(cloud, point(8, line), point(40, line), 2*u, StrokeCap.Round)
            Sky.RAIN, Sky.DRIZZLE -> for (x in listOf(14, 25, 36))
                drawLine(rain, point(x, 36), point(x - 3, if (sky == Sky.RAIN) 44 else 39), 3*u, StrokeCap.Round)
            Sky.SNOW -> for (x in listOf(12, 23, 34)) drawCircle(cloud, 2.5f*u, point(x, 40))
            Sky.STORM -> drawPath(Path().apply {
                moveTo(23*u, 26*u); lineTo(16*u, 38*u); lineTo(23*u, 38*u)
                lineTo(21*u, 47*u); lineTo(33*u, 33*u); lineTo(26*u, 33*u); lineTo(30*u, 26*u)
                close()
            }, sun)
            else -> Unit
        }
    }
}
