package br.com.hardwaremonitor

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.*
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlin.math.roundToInt

private fun percent(value: Float?) = value?.let { "${it.roundToInt()}%" } ?: "—"
private fun sensors(reading: Reading?): String {
    val temp = reading?.temperature?.roundToInt()
    val power = reading?.power?.roundToInt()
    return "${temp ?: "—"} °C   ·   ${power ?: "—"} W"
}
private fun gib(bytes: Long?) = bytes?.let { "%.1f".format(Br, it / 1073741824.0) } ?: "—"
private fun speed(bytes: Long?) = when {
    bytes == null -> "—"
    bytes < 1000 -> "$bytes B/s"
    bytes < 1000000 -> "%.1f kB/s".format(Br, bytes / 1e3)
    else -> "%.1f MB/s".format(Br, bytes / 1e6)
}

@Composable
fun Metrics(history: List<Telemetry>, modifier: Modifier) {
    val now = history.lastOrNull()
    Column(modifier, verticalArrangement = Arrangement.spacedBy(12.dp)) {
        Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            Metric("CPU", percent(now?.cpu?.usage), sensors(now?.cpu), history.map { it.cpu.usage })
            Metric("GPU", percent(now?.gpu?.usage), sensors(now?.gpu), history.map { it.gpu.usage })
        }
        Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            Metric("Memória", percent(now?.memory), "${gib(now?.used)} / ${gib(now?.total)} GiB",
                history.map { it.memory })
            Metric("Rede", "↓ ${speed(now?.download)}", "↑ ${speed(now?.upload)}",
                history.map { it.download?.toFloat() }, history.map { it.upload?.toFloat() })
        }
    }
}

@Composable
private fun RowScope.Metric(label: String, value: String, detail: String,
                            values: List<Float?>, uploads: List<Float?>? = null) {
    Column(Modifier.weight(1f).fillMaxHeight().background(Panel, RoundedCornerShape(22.dp))
        .padding(horizontal = 18.dp, vertical = 14.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.size(8.dp).background(Blue, CircleShape))
            Spacer(Modifier.width(8.dp))
            Text(label, color = Snow, fontWeight = FontWeight.Medium, fontSize = 16.sp)
            Spacer(Modifier.weight(1f))
            Text(value, color = Snow, fontSize = if (uploads == null) 24.sp else 17.sp,
                fontWeight = FontWeight.SemiBold, maxLines = 1)
        }
        Text(detail, color = Muted, fontSize = 14.sp, maxLines = 1)
        Spacer(Modifier.height(10.dp))
        val peak = if (uploads == null) 100f else
            maxOf(1f, (values + uploads).filterNotNull().maxOrNull() ?: 0f)
        Box(Modifier.fillMaxWidth().weight(1f)) {
            Sparkline(values, peak, Color(0xFF5187FF), true)
            if (uploads != null) Sparkline(uploads, peak, Muted, false)
        }
    }
}

@Composable
private fun Sparkline(values: List<Float?>, peak: Float, color: Color, fill: Boolean) {
    Canvas(Modifier.fillMaxSize()) {
        val h = size.height
        val w = size.width
        if (fill) for (i in 0..3) {
            val y = i * h / 3
            drawLine(Snow.copy(.07f), Offset(0f, y), Offset(w, y), 1.dp.toPx())
        }
        val step = (w - 8.dp.toPx()) / 59
        var index = 0
        while (index < values.size) {
            if (values[index] == null) { index++; continue }
            val start = index
            val path = Path()
            fun x(i: Int) = w - 4.dp.toPx() - (values.lastIndex - i) * step
            fun y(i: Int) = h * (1 - (values[i]!! / peak).coerceIn(0f, 1f))
            path.moveTo(x(start), y(start))
            index++
            while (index < values.size && values[index] != null) {
                path.lineTo(x(index), y(index))
                index++
            }
            val end = index - 1
            drawPath(path, color, style = Stroke(2.dp.toPx(), cap = StrokeCap.Round, join = StrokeJoin.Round))
            if (fill) {
                path.lineTo(x(end), h)
                path.lineTo(x(start), h)
                path.close()
                drawPath(path, Brush.verticalGradient(listOf(color.copy(.28f), color.copy(.01f))))
            }
            if (end == values.lastIndex) drawCircle(color, 3.dp.toPx(), Offset(x(end), y(end)))
        }
    }
}
