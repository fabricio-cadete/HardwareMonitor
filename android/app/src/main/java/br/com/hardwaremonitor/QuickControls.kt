package br.com.hardwaremonitor

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.*
import androidx.compose.ui.graphics.*
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

@Composable
internal fun RightPanel(history: List<Telemetry>, send: (Quick, Int) -> Unit, modifier: Modifier) {
    val controls = history.lastOrNull()?.controls
    val discord = controls?.discord
    val system = controls?.system
    var explain by remember { mutableStateOf(false) }
    if (explain) AlertDialog(
        onDismissRequest = { explain = false },
        title = { Text("Conectar o Discord") },
        text = { Text("No PC, abra o Discord e selecione “Conectar Discord” no ícone do Hardware Monitor na bandeja. O aplicativo precisa de acesso ao RPC de voz do Discord.") },
        confirmButton = { TextButton(onClick = { explain = false }) { Text("Entendi") } }
    )
    Column(modifier, verticalArrangement = Arrangement.spacedBy(14.dp)) {
        Metrics(history, Modifier.weight(1f).fillMaxWidth())
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text("Controles rápidos", color = Snow, fontSize = 21.sp, fontWeight = FontWeight.Medium,
                modifier = Modifier.weight(1f))
            if (controls != null && discord == null) {
                Text("Conectar Discord", color = Accent, fontSize = 14.sp,
                    modifier = Modifier.clickable { explain = true }.padding(6.dp))
            }
        }
        Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            Tile("Microfone", "Discord", Quick.DISCORD_MIC, discord?.mute, send)
            Tile("Áudio", "Discord", Quick.DISCORD_DEAF, discord?.deaf, send)
            Tile("Som do PC", "Windows", Quick.SYSTEM_MUTE, system?.muted, send)
        }
        Box(Modifier.fillMaxWidth().background(Panel, RoundedCornerShape(20.dp))
            .padding(horizontal = 20.dp, vertical = 6.dp)) {
            VolumeControl(system?.let { Volume(0, it.percent) }, true, system?.muted == true) {
                send(Quick.SYSTEM_VOLUME, it.percent)
            }
        }
    }
}

@Composable
private fun RowScope.Tile(label: String, source: String, control: Quick, muted: Boolean?,
                          send: (Quick, Int) -> Unit) {
    val shape = RoundedCornerShape(20.dp)
    val color = when (muted) { true -> Red; false -> Snow; null -> Muted }
    val background = when (muted) { true -> Color(0xFF361419); false -> Blue; null -> Panel }
    val state = when (muted) { true -> "Silenciado"; false -> "Ativo"; null -> "Indisponível" }
    Column(Modifier.weight(1f).height(124.dp).clip(shape).background(background)
        .then(if (muted == true) Modifier.border(1.dp, Red.copy(.58f), shape) else Modifier)
        .clickable(enabled = muted != null, role = Role.Button,
            onClickLabel = if (muted == true) "Ativar" else "Silenciar") {
            send(control, if (muted == true) 0 else 1)
        }.padding(15.dp), verticalArrangement = Arrangement.SpaceBetween) {
        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween) {
            DeviceIcon(control, color, muted == true)
            Text(source, color = color.copy(.84f), fontSize = 12.sp, fontWeight = FontWeight.Medium)
        }
        Column {
            Text(label, color = color, fontSize = 17.sp, fontWeight = FontWeight.SemiBold, maxLines = 1)
            Text(state, color = color.copy(.86f), fontSize = 13.sp, maxLines = 1)
        }
    }
}

@Composable
private fun DeviceIcon(control: Quick, color: Color, muted: Boolean) {
    Canvas(Modifier.size(29.dp)) {
        val u = size.width / 24
        fun p(x: Int, y: Int) = Offset(x*u, y*u)
        val stroke = Stroke(width = 1.9f*u, cap = StrokeCap.Round, join = StrokeJoin.Round)
        fun line(a: Offset, b: Offset) = drawLine(color, a, b, stroke.width, StrokeCap.Round)
        when (control) {
            Quick.DISCORD_MIC -> {
                drawRoundRect(color, p(9,2), Size(6*u,12*u), CornerRadius(3*u), style = stroke)
                drawArc(color, 0f, 180f, false, p(5,4), Size(14*u,14*u), style = stroke)
                line(p(12,18), p(12,22))
                line(p(9,22), p(15,22))
            }
            Quick.DISCORD_DEAF -> {
                drawArc(color, 180f, 180f, false, p(3,3), Size(18*u,18*u), style = stroke)
                for (x in listOf(3,16)) drawRoundRect(color, p(x,12), Size(5*u,9*u), CornerRadius(2*u), style = stroke)
            }
            else -> {
                drawPath(Path().apply {
                    moveTo(2*u, 9*u)
                    for ((x,y) in listOf(6 to 9,12 to 4,12 to 20,6 to 15,2 to 15)) lineTo(x*u,y*u)
                    close()
                }, color, style = stroke)
                drawArc(color, -50f, 100f, false, p(8,7), Size(10*u,10*u), style = stroke)
                drawArc(color, -50f, 100f, false, p(4,3), Size(18*u,18*u), style = stroke)
            }
        }
        if (muted) {
            drawLine(Color(0xFF361419), p(2,2), p(22,22), 5*u, StrokeCap.Round)
            line(p(2,2), p(22,22))
        }
    }
}
