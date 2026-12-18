package br.com.hardwaremonitor

import android.net.LocalSocket
import android.net.LocalSocketAddress
import androidx.lifecycle.ViewModel
import java.io.EOFException
import java.io.IOException
import java.nio.ByteBuffer
import kotlinx.coroutines.*
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.flow.*
import org.json.JSONException

enum class Action(val command: Char) { PREVIOUS('P'), TOGGLE('T'), NEXT('N') }
enum class Quick(val code: Char) {
    SYSTEM_VOLUME('V'), SYSTEM_MUTE('S'), DISCORD_MIC('M'), DISCORD_DEAF('D');

    fun packet(value: Int): ByteArray {
        require(value in 0..(if (this == SYSTEM_VOLUME) 100 else 1))
        return byteArrayOf('Q'.code.toByte(), code.code.toByte(), value.toByte())
    }
}

internal fun volumeCommand(volume: Volume): ByteArray {
    require(volume.percent in 0..100)
    return ByteBuffer.allocate(6).put('V'.code.toByte()).putInt(volume.session)
        .put(volume.percent.toByte()).array()
}
enum class Status { IDLE, CONNECTING, CONNECTED, RETRY, DENIED }
data class Dashboard(val status: Status = Status.IDLE, val samples: List<Telemetry> = emptyList())

class MonitorViewModel : ViewModel() {
    private val pin = MutableStateFlow<String?>(null)
    private val state = MutableStateFlow(Dashboard())
    val dashboard = state.asStateFlow()
    private var commands: Channel<ByteArray>? = null

    fun connect(code: String) { pin.value = code }
    fun disconnect() {
        pin.value = null
        state.value = Dashboard()
    }
    fun send(action: Action) { commands?.trySend(byteArrayOf(action.command.code.toByte())) }
    fun quick(control: Quick, value: Int) { commands?.trySend(control.packet(value)) }
    fun setVolume(volume: Volume) { commands?.trySend(volumeCommand(volume)) }

    // Called only while the Activity is visible. Never persist the PIN.
    suspend fun observeUsb() = pin.collectLatest { code ->
        if (code == null) return@collectLatest
        state.value = Dashboard(Status.CONNECTING)
        while (currentCoroutineContext().isActive) {
            val queue = Channel<ByteArray>(1)
            commands = queue
            try {
                receive(code, queue)
                state.value = Dashboard(Status.DENIED)
                pin.value = null
                return@collectLatest
            } catch (_: IOException) {
                currentCoroutineContext().ensureActive()
                state.value = Dashboard(Status.RETRY)
            } catch (_: JSONException) {
                state.value = Dashboard(Status.RETRY)
            } finally {
                commands = null
                queue.cancel()
            }
            delay(2000)
        }
    }

    private suspend fun receive(code: String, queue: Channel<ByteArray>) = coroutineScope {
        val socket = LocalSocket()
        // Close a blocking read immediately on lifecycle cancellation.
        val closer = launch(start = CoroutineStart.UNDISPATCHED) {
            try { awaitCancellation() } finally { runCatching { socket.close() } }
        }
        try {
            withContext(Dispatchers.IO) {
                socket.connect(LocalSocketAddress("hardwaremonitor.v1"))
                socket.soTimeout = 5000
                val uid = socket.peerCredentials.uid
                if (uid != 2000 && uid != 0) throw IOException("Peer não autorizado")
                val output = socket.outputStream
                output.write("$code\n".toByteArray())
                val input = socket.inputStream.bufferedReader()
                var history = emptyList<Telemetry>()
                val writer = launch {
                    for (command in queue) output.write(command)
                }
                try {
                    while (isActive) {
                        val line = input.readLine() ?: throw EOFException()
                        if (line == "denied") break
                        val sample = Telemetry.parse(line)
                        ensureActive()
                        history = history.takeLast(59) + sample
                        state.value = Dashboard(Status.CONNECTED, history)
                    }
                } finally {
                    writer.cancel()
                }
            }
        } finally {
            closer.cancel()
            runCatching { socket.close() }
        }
    }
}
