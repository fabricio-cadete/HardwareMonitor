package br.com.hardwaremonitor

import org.json.JSONObject

data class Reading(
    val usage: Float? = null,
    val temperature: Float? = null,
    val power: Float? = null
)

data class Volume(val session: Int, val percent: Int)

data class SystemSound(val percent: Int, val muted: Boolean)
data class DiscordVoice(val mute: Boolean, val deaf: Boolean)
data class Controls(val system: SystemSound?, val discord: DiscordVoice?)

data class Track(
    val title: String, val artist: String, val playing: Boolean,
    val canToggle: Boolean, val canPrevious: Boolean, val canNext: Boolean, val volume: Volume?
)

data class Telemetry(
    val cpu: Reading, val gpu: Reading, val used: Long?, val total: Long?,
    val download: Long?, val upload: Long?, val track: Track?, val rejected: Boolean,
    val controls: Controls? = null
) {
    val memory: Float? get() = if (used != null && total != null && total > 0)
        100f * used / total else null

    companion object {
        fun parse(line: String): Telemetry {
            val frame = JSONObject(line)
            val hw = frame.getJSONObject("hardware")
            val ram = hw.optJSONObject("ram")
            val network = hw.optJSONObject("network")
            val track = frame.optJSONObject("media")?.run {
                Track(getString("title"), getString("artist"), getBoolean("playing"),
                    getBoolean("canToggle"), getBoolean("canPrevious"), getBoolean("canNext"),
                    optJSONObject("volume")?.run {
                        Volume(getInt("session"), getInt("percent")).takeIf { it.percent in 0..100 }
                    })
            }
            return Telemetry(
                hw.getJSONObject("cpu").reading(), hw.optJSONObject("gpu").reading(),
                ram?.getLong("usedBytes"), ram?.getLong("totalBytes"),
                network?.getLong("downloadBps"), network?.getLong("uploadBps"),
                track, frame.opt("commandOk") == false,
                frame.optJSONObject("controls")?.run {
                    Controls(optJSONObject("system")?.run {
                        SystemSound(getInt("percent").coerceIn(0, 100), getBoolean("muted"))
                    }, optJSONObject("discord")?.run {
                        DiscordVoice(getBoolean("mute"), getBoolean("deaf"))
                    })
                }
            )
        }

        private fun JSONObject?.reading() = Reading(
            this?.number("usage"), this?.number("temperatureC"), this?.number("watts")
        )

        private fun JSONObject.number(key: String) = optDouble(key).toFloat().takeIf { it.isFinite() }
    }
}
