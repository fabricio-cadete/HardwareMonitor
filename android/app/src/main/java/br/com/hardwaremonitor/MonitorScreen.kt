package br.com.hardwaremonitor

import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.*
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import java.time.LocalDateTime
import java.time.format.DateTimeFormatter
import java.util.Locale
import kotlin.math.roundToInt
import kotlinx.coroutines.delay

internal val Blue = Color(0xFF0746D9)
internal val Accent = Color(0xFF82ACFF)
internal val Red = Color(0xFFFF5765)
internal val Muted = Color(0xFFA2AABA)
internal val Ink = Color(0xFF050608)
internal val Panel = Color(0xFF12151D)
internal val Snow = Color(0xFFF2F7FA)
internal val Br = Locale.forLanguageTag("pt-BR")
private val TimeFormat = DateTimeFormatter.ofPattern("HH:mm", Br)
private val DateFormat = DateTimeFormatter.ofPattern("EEEE, d 'de' MMMM", Br)

@Composable
fun MonitorScreen(data: Dashboard, connect: (String) -> Unit, disconnect: () -> Unit,
                  send: (Action) -> Unit, setVolume: (Volume) -> Unit, quick: (Quick, Int) -> Unit) {
    MaterialTheme(colorScheme = darkColorScheme(primary = Accent, background = Ink, surface = Panel, onSurface = Snow)) {
        val sample = data.samples.lastOrNull()
        val paired = data.status != Status.IDLE && data.status != Status.DENIED
        var askDisconnect by remember { mutableStateOf(false) }
        if (askDisconnect) {
            AlertDialog(
                onDismissRequest = { askDisconnect = false },
                title = { Text("Desconectar do PC?") },
                text = { Text("Para conectar novamente, digite o PIN do servidor.") },
                confirmButton = { TextButton(onClick = { askDisconnect = false; disconnect() }) { Text("Desconectar") } },
                dismissButton = { TextButton(onClick = { askDisconnect = false }) { Text("Cancelar") } }
            )
        }
        BoxWithConstraints(Modifier.fillMaxSize().background(Ink).displayCutoutPadding().imePadding()) {
            val wide = maxWidth >= 780.dp && maxWidth > maxHeight
            val pad = if (wide) 32.dp else 20.dp
            val viewport = maxHeight
            Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(pad)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Icon(painterResource(R.drawable.ic_monitor), null,
                        Modifier.size(38.dp).clip(RoundedCornerShape(12.dp)), tint = Color.Unspecified)
                    Spacer(Modifier.width(12.dp))
                    Text("Hardware Monitor", color = Snow, fontSize = 19.sp, fontWeight = FontWeight.Medium,
                        modifier = Modifier.weight(1f))
                    val live = data.status == Status.CONNECTED
                    val status = when (data.status) {
                        Status.CONNECTED -> "USB conectado"
                        Status.RETRY -> "Aguardando USB"
                        Status.CONNECTING -> "Conectando…"
                        else -> "Desconectado"
                    }
                    Row(Modifier.clip(CircleShape).background(if (live) Blue.copy(.24f) else Panel)
                        .clickable(enabled = paired) { askDisconnect = true }
                        .padding(horizontal = 16.dp, vertical = 12.dp), verticalAlignment = Alignment.CenterVertically) {
                        val color = if (live) Accent else Muted
                        Box(Modifier.size(8.dp).background(color, CircleShape))
                        Spacer(Modifier.width(8.dp))
                        Text(status, color = color, fontSize = 14.sp)
                    }
                }
                Spacer(Modifier.height(24.dp))
                val left: @Composable ColumnScope.() -> Unit = {
                    Clock(if (wide) Modifier.weight(1f) else Modifier.height(310.dp))
                    if (paired) Player(sample, data.status, send, disconnect, setVolume)
                    else Pairing(data.status == Status.DENIED, connect)
                }
                if (wide) {
                    Row(Modifier.height((viewport - pad * 2 - 70.dp).coerceAtLeast(565.dp)),
                        horizontalArrangement = Arrangement.spacedBy(30.dp)) {
                        Column(Modifier.weight(.46f).fillMaxHeight(), content = left)
                        RightPanel(data.samples, quick, Modifier.weight(.54f).fillMaxHeight())
                    }
                } else {
                    left()
                    Spacer(Modifier.height(18.dp))
                    RightPanel(data.samples, quick, Modifier.fillMaxWidth().height(685.dp))
                }
            }
        }
    }
}

@Composable
private fun Clock(modifier: Modifier) {
    var now by remember { mutableStateOf(LocalDateTime.now()) }
    LaunchedEffect(Unit) {
        while (true) {
            now = LocalDateTime.now()
            delay(1000 - System.currentTimeMillis() % 1000)
        }
    }
    BoxWithConstraints(modifier.fillMaxWidth(), contentAlignment = Alignment.Center) {
        val size = minOf(maxWidth.value * .35f, maxHeight.value * .46f, 202f)
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            Text(now.format(DateFormat).replaceFirstChar { it.uppercase(Br) }, color = Muted, fontSize = 21.sp)
            Text(now.format(TimeFormat), fontSize = size.sp, lineHeight = (size * 1.12f).sp,
                fontWeight = FontWeight.Light, letterSpacing = (-size * .055f).sp, color = Snow, maxLines = 1)
            WeatherWidget()
        }
    }
}

@Composable
private fun Pairing(denied: Boolean, connect: (String) -> Unit) {
    var code by remember { mutableStateOf("") }
    Column(Modifier.fillMaxWidth().background(Panel, RoundedCornerShape(26.dp)).padding(22.dp)) {
        Text("Conectar por USB", fontWeight = FontWeight.Medium, fontSize = 21.sp, color = Snow)
        Spacer(Modifier.height(8.dp))
        Text(if (denied) "PIN incorreto. Confira o código no PC." else "Conecte o cabo e informe o PIN exibido no PC.",
            color = if (denied) Color(0xFFFFAD95) else Muted)
        Spacer(Modifier.height(16.dp))
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            OutlinedTextField(code, { value -> code = value.filter { it in '0'..'9' }.take(8) },
                Modifier.weight(1f), placeholder = { Text("8 dígitos") }, singleLine = true,
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.NumberPassword),
                visualTransformation = PasswordVisualTransformation(), shape = RoundedCornerShape(16.dp))
            Button({ connect(code) }, enabled = code.length == 8, modifier = Modifier.height(54.dp)) { Text("Conectar") }
        }
    }
}

@Composable
private fun Player(sample: Telemetry?, status: Status, send: (Action) -> Unit,
                   disconnect: () -> Unit, setVolume: (Volume) -> Unit) {
    val track = sample?.track
    Column(Modifier.fillMaxWidth().background(Panel, RoundedCornerShape(26.dp)).padding(24.dp)) {
        if (sample == null) {
            Text(if (status == Status.RETRY) "Aguardando o PC" else "Conectando…", color = Snow, fontSize = 22.sp)
            Text("Verifique o cabo e execute o script USB no PC.", color = Muted, modifier = Modifier.padding(vertical = 12.dp))
            TextButton(disconnect) { Text("Cancelar") }
            return@Column
        }
        Text(if (sample.rejected) "Comando não aplicado" else if (track?.playing == true) "REPRODUZINDO" else "MÍDIA",
            color = Accent, fontSize = 12.sp, letterSpacing = 1.6.sp, fontWeight = FontWeight.Bold)
        Spacer(Modifier.height(10.dp))
        Text(track?.title?.ifBlank { "Sem título" } ?: "Nenhuma mídia ativa", fontSize = 23.sp, color = Snow,
            maxLines = 1, overflow = TextOverflow.Ellipsis, fontWeight = FontWeight.Medium)
        Text(track?.artist?.ifBlank { if (track.playing) "Em reprodução" else "Pausado" } ?: "Abra um player no PC",
            color = Muted, maxLines = 1, overflow = TextOverflow.Ellipsis, fontSize = 16.sp)
        Spacer(Modifier.height(20.dp))
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(24.dp, Alignment.CenterHorizontally),
            verticalAlignment = Alignment.CenterVertically) {
            Control(Action.PREVIOUS, track?.canPrevious == true, false, send)
            Control(Action.TOGGLE, track?.canToggle == true, track?.playing == true, send)
            Control(Action.NEXT, track?.canNext == true, false, send)
        }
        if (track != null) {
            Spacer(Modifier.height(10.dp))
            VolumeControl(track.volume, setVolume = setVolume)
        }
    }
}

@Composable
internal fun VolumeControl(volume: Volume?, system: Boolean = false, muted: Boolean = false, setVolume: (Volume) -> Unit) {
    var drag by remember(volume?.session) { mutableStateOf<Float?>(null) }
    var pending by remember(volume?.session) { mutableStateOf<Int?>(null) }
    LaunchedEffect(pending, volume?.percent) {
        if (pending != null && pending != volume?.percent) delay(2400)
        pending = null
    }
    val level = drag ?: pending?.toFloat() ?: volume?.percent?.toFloat() ?: 0f
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        Text(if (system) "Volume do sistema" else "Volume da mídia", color = Muted, fontSize = 15.sp)
        if (volume == null) {
            Text("Indisponível", color = Muted, fontSize = 14.sp)
        } else {
            Slider(value = level, onValueChange = { drag = it }, valueRange = 0f..100f,
                colors = SliderDefaults.colors(thumbColor = if (muted) Red else Accent,
                    activeTrackColor = if (muted) Red else Blue, inactiveTrackColor = Color(0xFF303645)),
                modifier = Modifier.weight(1f).semantics {
                    contentDescription = if (system) "Volume do sistema" else "Volume do aplicativo"
                },
                onValueChangeFinished = {
                    drag?.roundToInt()?.let {
                        pending = it
                        setVolume(volume.copy(percent = it))
                    }
                    drag = null
                })
            Text("${level.roundToInt()}%", color = Snow, fontSize = 15.sp, modifier = Modifier.width(46.dp))
        }
    }
}

@Composable
private fun Control(action: Action, enabled: Boolean, playing: Boolean, send: (Action) -> Unit) {
    val main = action == Action.TOGGLE
    val label = when (action) {
        Action.PREVIOUS -> "Faixa anterior"
        Action.NEXT -> "Próxima faixa"
        Action.TOGGLE -> if (playing) "Pausar" else "Reproduzir"
    }
    val background = if (main && enabled) Blue else Color(0xFF232834)
    val color = if (!enabled) Muted.copy(.4f) else Snow
    IconButton(onClick = { send(action) }, enabled = enabled, modifier = Modifier
        .size(if (main) 64.dp else 50.dp).background(background, CircleShape)) {
        Canvas(Modifier.size(24.dp).semantics { contentDescription = label }) {
            val w = size.width
            if (playing) {
                for (x in listOf(.2f, .58f)) drawRect(color, Offset(x*w, .1f*w), Size(.22f*w, .8f*w))
            } else {
                val prev = action == Action.PREVIOUS
                drawPath(Path().apply {
                    moveTo((if (prev) .86f else .14f)*w, .08f*w)
                    lineTo((if (prev) .14f else .86f)*w, .5f*w)
                    lineTo((if (prev) .86f else .14f)*w, .92f*w)
                    close()
                }, color)
                if (!main) drawRect(color, Offset((if (prev) .05f else .85f)*w, .1f*w), Size(.1f*w, .8f*w))
            }
        }
    }
}
