package com.aura.core.system.weather

import android.annotation.SuppressLint
import android.content.Context
import android.location.Location
import android.location.LocationManager
import android.os.CancellationSignal
import android.util.AtomicFile
import androidx.core.content.ContextCompat
import com.aura.core.model.config.WeatherPrefs
import com.aura.core.model.config.WeatherSource
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.double
import kotlinx.serialization.json.doubleOrNull
import kotlinx.serialization.json.int
import kotlinx.serialization.json.intOrNull
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.contentOrNull
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder
import java.util.Locale
import kotlin.coroutines.resume
import kotlin.math.roundToInt

enum class WeatherCondition { Clear, PartlyCloudy, Cloudy, Fog, Drizzle, Rain, Snow, Thunder }

@Serializable
data class DayForecast(val dateIso: String, val minC: Double, val maxC: Double, val code: Int)

@Serializable
data class WeatherReport(
    val fetchedMs: Long,
    val place: String?,
    val temperatureC: Double,
    val feelsLikeC: Double?,
    val humidity: Int?,
    val windKmh: Double?,
    val code: Int,
    val isDay: Boolean,
    val days: List<DayForecast>,
) {
    val condition: WeatherCondition get() = WeatherService.condition(code)
}

@Serializable
data class Place(val name: String, val country: String?, val latitude: Double, val longitude: Double)

/**
 * Weather from Open-Meteo (no account, no key). Requests are made only after the user agreed, in
 * Settings or when Luma asked, and only while a weather widget is shown or when the user asks
 * Luma about the weather. For the user's own place that is at most every 30 minutes: the last
 * report is cached on the device. They contain only coordinates rounded to two decimals (≈1 km),
 * and the name of a city that is looked up.
 */
class WeatherService(private val context: Context) {
    private val cache = AtomicFile(File(context.filesDir, "weather/last.json"))
    private val json = Json { ignoreUnknownKeys = true }

    fun cached(): WeatherReport? = runCatching { json.decodeFromString(WeatherReport.serializer(), String(cache.readFully())) }.getOrNull()

    /** Returns a fresh-enough report, fetching when the cache is older than [maxAgeMs]. */
    suspend fun report(prefs: WeatherPrefs, maxAgeMs: Long = 30 * 60_000L): Result<WeatherReport> {
        if (!prefs.consented) return Result.failure(IllegalStateException("consent"))
        val own = prefs.city.takeIf { prefs.source == WeatherSource.City }
        cached()?.let { if (it.place == own && System.currentTimeMillis() - it.fetchedMs < maxAgeMs) return Result.success(it) }
        val coords = when (prefs.source) {
            WeatherSource.City -> prefs.latitude?.let { lat -> prefs.longitude?.let { lon -> Triple(lat, lon, prefs.city) } }
            WeatherSource.Device -> deviceLocation()?.let { Triple(it.latitude, it.longitude, null) }
        } ?: return Result.failure(IllegalStateException("location"))
        return withContext(Dispatchers.IO) {
            runCatching { fetch(coords.first, coords.second, coords.third) }.onSuccess { r ->
                cache.baseFile.parentFile?.mkdirs()
                val out = cache.startWrite()
                runCatching { out.write(json.encodeToString(WeatherReport.serializer(), r).toByteArray()); cache.finishWrite(out) }.onFailure { cache.failWrite(out) }
            }
        }
    }

    /** The forecast for another place the user asked about; it is not kept. */
    suspend fun forecast(place: Place): Result<WeatherReport> = withContext(Dispatchers.IO) { runCatching { fetch(place.latitude, place.longitude, place.name) } }

    private fun fetch(lat: Double, lon: Double, place: String?): WeatherReport {
        val q = "latitude=${round(lat)}&longitude=${round(lon)}" +
            "&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,is_day,wind_speed_10m" +
            "&daily=temperature_2m_max,temperature_2m_min,weather_code&timezone=auto&forecast_days=$FORECAST_DAYS"
        val root = json.parseToJsonElement(get("https://api.open-meteo.com/v1/forecast?$q")).jsonObject
        val cur = root.getValue("current").jsonObject
        val daily = root["daily"]?.jsonObject
        val days = daily?.let { d ->
            val t = d.getValue("time").jsonArray
            t.indices.map { i ->
                DayForecast(
                    t[i].jsonPrimitive.content,
                    d.getValue("temperature_2m_min").jsonArray[i].jsonPrimitive.double,
                    d.getValue("temperature_2m_max").jsonArray[i].jsonPrimitive.double,
                    d.getValue("weather_code").jsonArray[i].jsonPrimitive.int,
                )
            }
        }.orEmpty()
        return WeatherReport(
            fetchedMs = System.currentTimeMillis(),
            place = place,
            temperatureC = cur.getValue("temperature_2m").jsonPrimitive.double,
            feelsLikeC = cur["apparent_temperature"]?.jsonPrimitive?.doubleOrNull,
            humidity = cur["relative_humidity_2m"]?.jsonPrimitive?.intOrNull,
            windKmh = cur["wind_speed_10m"]?.jsonPrimitive?.doubleOrNull,
            code = cur.getValue("weather_code").jsonPrimitive.int,
            isDay = cur["is_day"]?.jsonPrimitive?.intOrNull != 0,
            days = days,
        )
    }

    /** City search for the weather location (sends only the typed name). */
    suspend fun searchPlaces(name: String, language: String = Locale.getDefault().language): Result<List<Place>> = withContext(Dispatchers.IO) {
        runCatching {
            val url = "https://geocoding-api.open-meteo.com/v1/search?count=6&format=json&language=${URLEncoder.encode(language, "UTF-8")}&name=${URLEncoder.encode(name.trim(), "UTF-8")}"
            val root = json.parseToJsonElement(get(url)).jsonObject
            root["results"]?.jsonArray?.map { it.jsonObject }?.map { o: JsonObject ->
                Place(o.getValue("name").jsonPrimitive.content, o["country"]?.jsonPrimitive?.contentOrNull, o.getValue("latitude").jsonPrimitive.double, o.getValue("longitude").jsonPrimitive.double)
            }.orEmpty()
        }
    }

    private fun get(url: String): String {
        val c = URL(url).openConnection() as HttpURLConnection
        c.connectTimeout = 10_000
        c.readTimeout = 10_000
        c.setRequestProperty("User-Agent", "AuraLauncher")
        try {
            if (c.responseCode !in 200..299) error("HTTP ${c.responseCode}")
            return c.inputStream.use { String(it.readBytes()) }
        } finally {
            c.disconnect()
        }
    }

    @SuppressLint("MissingPermission")
    private suspend fun deviceLocation(): Location? {
        if (ContextCompat.checkSelfPermission(context, android.Manifest.permission.ACCESS_COARSE_LOCATION) != android.content.pm.PackageManager.PERMISSION_GRANTED) return null
        val lm = context.getSystemService(LocationManager::class.java)
        val provider = listOf(LocationManager.NETWORK_PROVIDER, LocationManager.FUSED_PROVIDER, LocationManager.GPS_PROVIDER)
            .firstOrNull { runCatching { lm.isProviderEnabled(it) }.getOrDefault(false) } ?: return null
        lm.getLastKnownLocation(provider)?.takeIf { System.currentTimeMillis() - it.time < 3 * 3_600_000L }?.let { return it }
        return withTimeoutOrNull(15_000) {
            suspendCancellableCoroutine { cont ->
                val signal = CancellationSignal()
                cont.invokeOnCancellation { signal.cancel() }
                lm.getCurrentLocation(provider, signal, ContextCompat.getMainExecutor(context)) { cont.resume(it) }
            }
        }
    }

    companion object {
        /** Far enough for "how will it be next weekend?". */
        private const val FORECAST_DAYS = 10

        private fun round(v: Double) = (v * 100).roundToInt() / 100.0

        /** WMO weather interpretation codes. */
        fun condition(code: Int): WeatherCondition = when (code) {
            0 -> WeatherCondition.Clear
            1, 2 -> WeatherCondition.PartlyCloudy
            3 -> WeatherCondition.Cloudy
            45, 48 -> WeatherCondition.Fog
            in 51..57 -> WeatherCondition.Drizzle
            in 61..67, in 80..82 -> WeatherCondition.Rain
            in 71..77, 85, 86 -> WeatherCondition.Snow
            in 95..99 -> WeatherCondition.Thunder
            else -> WeatherCondition.Cloudy
        }
    }
}
