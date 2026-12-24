package com.safetyper.android

import android.content.Context
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import okhttp3.OkHttpClient
import okhttp3.Request
import org.apache.commons.compress.archivers.tar.TarArchiveInputStream
import org.apache.commons.compress.compressors.bzip2.BZip2CompressorInputStream
import java.io.BufferedInputStream
import java.io.File
import java.io.FileInputStream
import java.io.FileOutputStream
import java.util.concurrent.TimeUnit

data class AndroidVoiceModelSpec(
    val id: String,
    val name: String,
    val description: String,
    val sizeMb: Int,
    val archiveDir: String,
    val downloadUrl: String = "",
    val directFiles: List<Pair<String, String>> = emptyList()
)

class VoiceModelManager(private val context: Context) {
    companion object {
        val CATALOG = listOf(
            AndroidVoiceModelSpec(
                id = "transcribepsy2-0.6b",
                name = "TranscribePsy2 0.6B (INT8)",
                description = "New · 19% fewer errors than Parakeet v3 · 25 languages at the same speed",
                sizeMb = 640,
                archiveDir = "sherpa-onnx-transcribepsy2-0.6b-int8",
                directFiles = listOf(
                    "encoder.int8.onnx" to "https://huggingface.co/mujoosmanovic/sherpa-onnx-transcribepsy2-0.6b-int8/resolve/main/encoder.int8.onnx",
                    "decoder.int8.onnx" to "https://huggingface.co/mujoosmanovic/sherpa-onnx-transcribepsy2-0.6b-int8/resolve/main/decoder.int8.onnx",
                    "joiner.int8.onnx" to "https://huggingface.co/mujoosmanovic/sherpa-onnx-transcribepsy2-0.6b-int8/resolve/main/joiner.int8.onnx",
                    "tokens.txt" to "https://huggingface.co/mujoosmanovic/sherpa-onnx-transcribepsy2-0.6b-int8/resolve/main/tokens.txt"
                )
            ),
            AndroidVoiceModelSpec(
                id = "moonshine-tiny",
                name = "Moonshine Tiny EN (INT8)",
                description = "Lightweight (~102 MB) · Instant on any Android CPU",
                sizeMb = 102,
                archiveDir = "sherpa-onnx-moonshine-tiny-en-int8",
                downloadUrl = "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-moonshine-tiny-en-int8.tar.bz2"
            ),
            AndroidVoiceModelSpec(
                id = "parakeet-tdt-v3",
                name = "NVIDIA Parakeet TDT v3 (INT8)",
                description = "Fast English + 25 European languages with native punctuation",
                sizeMb = 465,
                archiveDir = "sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8",
                downloadUrl = "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2"
            )
        )
    }

    private val http = OkHttpClient.Builder()
        .connectTimeout(20, TimeUnit.SECONDS)
        .readTimeout(120, TimeUnit.SECONDS)
        .build()

    val modelsRoot: File
        get() = File(context.filesDir, "models").apply { mkdirs() }

    fun modelDir(spec: AndroidVoiceModelSpec): File = File(modelsRoot, spec.archiveDir)

    fun isInstalled(spec: AndroidVoiceModelSpec): Boolean {
        val dir = modelDir(spec)
        if (!dir.isDirectory) return false
        val files = dir.listFiles() ?: return false
        return files.any { it.name.endsWith(".onnx") } &&
            files.any { it.name.contains("tokens") && it.name.endsWith(".txt") }
    }

    suspend fun downloadAndExtract(
        spec: AndroidVoiceModelSpec,
        onProgress: (percent: Int, stage: String) -> Unit
    ): Result<File> = withContext(Dispatchers.IO) {
        try {
            if (spec.directFiles.isNotEmpty()) {
                val targetDir = modelDir(spec).apply { mkdirs() }
                val expectedTotal = maxOf(1L, spec.sizeMb * 1_048_576L)
                var downloaded = 0L
                onProgress(1, "Downloading")

                for ((filename, url) in spec.directFiles) {
                    val part = File(targetDir, "$filename.part")
                    val dest = File(targetDir, filename)
                    val req = Request.Builder()
                        .url(url)
                        .header("User-Agent", "safetyper-android/0.2.0")
                        .build()
                    http.newCall(req).execute().use { resp ->
                        if (!resp.isSuccessful) {
                            return@withContext Result.failure(IllegalStateException("$filename HTTP ${resp.code}"))
                        }
                        val body = resp.body ?: return@withContext Result.failure(IllegalStateException("Empty body"))
                        body.byteStream().use { input ->
                            FileOutputStream(part).use { out ->
                                val buf = ByteArray(32 * 1024)
                                while (true) {
                                    val n = input.read(buf)
                                    if (n <= 0) break
                                    out.write(buf, 0, n)
                                    downloaded += n
                                    val pct = ((downloaded * 99) / expectedTotal).toInt().coerceIn(1, 99)
                                    onProgress(pct, "Downloading $pct%")
                                }
                            }
                        }
                    }
                    part.renameTo(dest)
                }
                onProgress(100, "Ready")
                return@withContext Result.success(targetDir)
            }

            val part = File(modelsRoot, "${spec.id}.tar.bz2.part")
            onProgress(1, "Downloading")

            val req = Request.Builder()
                .url(spec.downloadUrl)
                .header("User-Agent", "safetyper-android/0.2.0")
                .build()

            http.newCall(req).execute().use { resp ->
                if (!resp.isSuccessful) {
                    return@withContext Result.failure(IllegalStateException("HTTP ${resp.code}"))
                }
                val body = resp.body ?: return@withContext Result.failure(IllegalStateException("Empty body"))
                val total = body.contentLength().takeIf { it > 0 } ?: (spec.sizeMb * 1_048_576L)
                var downloaded = 0L
                body.byteStream().use { input ->
                    FileOutputStream(part).use { out ->
                        val buf = ByteArray(32 * 1024)
                        while (true) {
                            val n = input.read(buf)
                            if (n <= 0) break
                            out.write(buf, 0, n)
                            downloaded += n
                            val pct = ((downloaded * 90) / total).toInt().coerceIn(1, 90)
                            onProgress(pct, "Downloading $pct%")
                        }
                    }
                }
            }

            onProgress(92, "Extracting")
            FileInputStream(part).use { fis ->
                BZip2CompressorInputStream(BufferedInputStream(fis)).use { bz ->
                    TarArchiveInputStream(bz).use { tar ->
                        var entry = tar.nextEntry
                        while (entry != null) {
                            val outFile = File(modelsRoot, entry.name)
                            if (entry.isDirectory) {
                                outFile.mkdirs()
                            } else {
                                outFile.parentFile?.mkdirs()
                                FileOutputStream(outFile).use { fos ->
                                    tar.copyTo(fos)
                                }
                            }
                            entry = tar.nextEntry
                        }
                    }
                }
            }
            part.delete()
            onProgress(100, "Ready")
            Result.success(modelDir(spec))
        } catch (e: Exception) {
            Result.failure(e)
        }
    }
}
