package com.redro.connect.viewer

import android.graphics.BitmapFactory
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.DataInputStream
import java.io.DataOutputStream
import java.io.IOException
import java.net.InetSocketAddress
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLSocket
import javax.net.ssl.X509TrustManager

private val Red = Color(0xFFED343C)
private val Background = Color(0xFF111318)
private val Panel = Color(0xFF1B1E25)

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContent {
            MaterialTheme(
                colorScheme = darkColorScheme(
                    primary = Red,
                    onPrimary = Color.White,
                    background = Background,
                    surface = Panel,
                    onSurface = Color(0xFFF4F5F7)
                )
            ) {
                ViewerScreen()
            }
        }
    }
}

@Composable
private fun ViewerScreen() {
    var host by remember { mutableStateOf("") }
    var port by remember { mutableStateOf("47652") }
    var fingerprint by remember { mutableStateOf("") }
    var pairingCode by remember { mutableStateOf("") }
    var deviceName by remember { mutableStateOf("Redro Android") }
    var status by remember { mutableStateOf("Enter the Windows host details.") }
    var frameInfo by remember { mutableStateOf("No frames received") }
    var frame by remember { mutableStateOf<ImageBitmap?>(null) }
    var activeSocket by remember { mutableStateOf<SSLSocket?>(null) }
    var connectionJob by remember { mutableStateOf<Job?>(null) }
    var inputSender by remember { mutableStateOf<((JSONObject) -> Unit)?>(null) }
    var remoteText by remember { mutableStateOf("") }
    val scope = rememberCoroutineScope()
    val busy = connectionJob?.isActive == true

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(Background)
            .verticalScroll(rememberScrollState())
            .padding(18.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Surface(color = Red, shape = MaterialTheme.shapes.medium) {
                Text("R", modifier = Modifier.padding(horizontal = 16.dp, vertical = 9.dp), fontWeight = FontWeight.Bold, color = Color.White)
            }
            Column(modifier = Modifier.padding(start = 12.dp)) {
                Text("REDRO CONNECT", color = Red, fontWeight = FontWeight.Bold)
                Text("Secure desktop viewer", color = Color(0xFF9AA1AE), style = MaterialTheme.typography.labelSmall)
            }
        }

        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            OutlinedTextField(host, { host = it }, label = { Text("Host IP address") }, modifier = Modifier.fillMaxWidth(), singleLine = true, enabled = !busy)
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                OutlinedTextField(port, { port = it }, label = { Text("Port") }, modifier = Modifier.weight(0.7f), singleLine = true, enabled = !busy)
                OutlinedTextField(deviceName, { deviceName = it }, label = { Text("Device name") }, modifier = Modifier.weight(1.3f), singleLine = true, enabled = !busy)
            }
            OutlinedTextField(fingerprint, { fingerprint = it }, label = { Text("Host SHA-256 fingerprint") }, modifier = Modifier.fillMaxWidth(), singleLine = false, minLines = 2, enabled = !busy)
            OutlinedTextField(pairingCode, { pairingCode = it }, label = { Text("One-time pairing code") }, modifier = Modifier.fillMaxWidth(), singleLine = true, enabled = !busy)
            Text("View-only connection. Verify the fingerprint with the host before connecting.", color = Color(0xFFD8A35B), style = MaterialTheme.typography.bodySmall)
        }

        Button(
            onClick = {
                if (busy) {
                    activeSocket?.close()
                    connectionJob?.cancel()
                } else {
                    val selectedPort = port.toIntOrNull()
                    if (host.isBlank() || selectedPort == null || selectedPort !in 1..65535 || fingerprint.isBlank() || pairingCode.isBlank() || deviceName.isBlank()) {
                        status = "Complete the connection details with a valid port."
                    } else {
                        frame = null
                        frameInfo = "Waiting for first frame"
                        connectionJob = scope.launch {
                            var finalStatus = "Disconnected."
                            try {
                                status = "Checking the pinned host certificate..."
                                runPinnedViewerSession(
                                    host.trim(),
                                    selectedPort,
                                    fingerprint.trim(),
                                    pairingCode.trim(),
                                    deviceName.trim(),
                                    onSocket = { activeSocket = it },
                                    onStatus = { status = it },
                                    onInputSender = { inputSender = it },
                                    onFrame = { bitmap, bytes ->
                                        frame = bitmap
                                        frameInfo = "${bitmap.width} × ${bitmap.height} • ${bytes / 1024.0} KB"
                                    }
                                )
                            } catch (exception: CancellationException) {
                                finalStatus = "Disconnected."
                            } catch (exception: Exception) {
                                finalStatus = "Connection ended: ${exception.message ?: exception.javaClass.simpleName}"
                            } finally {
                                inputSender = null
                                activeSocket?.close()
                                activeSocket = null
                                connectionJob = null
                                status = finalStatus
                            }
                        }
                    }
                }
            },
            modifier = Modifier.fillMaxWidth(),
            colors = ButtonDefaults.buttonColors(containerColor = Red, contentColor = Color.White)
        ) {
            Text(if (busy) "Disconnect" else "Connect securely", fontWeight = FontWeight.Bold)
        }

        Surface(color = Panel, shape = MaterialTheme.shapes.large, modifier = Modifier.fillMaxWidth().height(360.dp)) {
            Box(
                contentAlignment = Alignment.Center,
                modifier = Modifier.fillMaxSize().padding(8.dp).pointerInput(inputSender, frame) {
                    val areaWidth = size.width.coerceAtLeast(1)
                    val areaHeight = size.height.coerceAtLeast(1)
                    awaitEachGesture {
                        val down = awaitFirstDown()
                        fun sendPointer(position: Offset) {
                            val x = (position.x / areaWidth * 65535f).toInt().coerceIn(0, 65535)
                            val y = (position.y / areaHeight * 65535f).toInt().coerceIn(0, 65535)
                            inputSender?.invoke(JSONObject().put("Type", "pointer").put("X", x).put("Y", y))
                        }
                        var scrolling = false
                        var previousY = down.position.y
                        sendPointer(down.position)
                        inputSender?.invoke(JSONObject().put("Type", "button").put("Button", "Left").put("Pressed", true))
                        do {
                            val event = awaitPointerEvent()
                            if (event.changes.size >= 2) {
                                if (!scrolling) {
                                    inputSender?.invoke(JSONObject().put("Type", "button").put("Button", "Left").put("Pressed", false))
                                    scrolling = true
                                }
                                val currentY = event.changes.take(2).map { it.position.y }.average().toFloat()
                                val delta = ((previousY - currentY) * 4f).toInt().coerceIn(-1200, 1200)
                                if (delta != 0)
                                    inputSender?.invoke(JSONObject().put("Type", "scroll").put("Delta", delta))
                                previousY = currentY
                            } else {
                                val change = event.changes.firstOrNull() ?: break
                                sendPointer(change.position)
                                previousY = change.position.y
                            }
                        } while (event.changes.any { it.pressed })
                        if (!scrolling)
                            inputSender?.invoke(JSONObject().put("Type", "button").put("Button", "Left").put("Pressed", false))
                    }
                }
            ) {
                val currentFrame = frame
                if (currentFrame != null) {
                    Image(currentFrame, contentDescription = "Remote desktop screen", modifier = Modifier.fillMaxSize(), contentScale = ContentScale.Fit)
                } else {
                    Text("Remote screen will appear here", color = Color(0xFF89909D))
                }
            }
        }

        Text(status, color = Color(0xFFC5CAD3), style = MaterialTheme.typography.bodySmall)
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
            OutlinedTextField(
                value = remoteText,
                onValueChange = { remoteText = it.take(512) },
                label = { Text("Type on the remote PC") },
                modifier = Modifier.weight(1f),
                enabled = inputSender != null,
                singleLine = true
            )
            Button(
                onClick = {
                    inputSender?.invoke(JSONObject().put("Type", "text").put("Text", remoteText))
                    remoteText = ""
                },
                enabled = inputSender != null && remoteText.isNotBlank(),
                colors = ButtonDefaults.buttonColors(containerColor = Red, contentColor = Color.White)
            ) {
                Text("Send")
            }
        }
        Text("One finger: move and click • Two fingers: scroll • Text: send to PC", color = Color(0xFF89909D), style = MaterialTheme.typography.labelSmall)
        Text(frameInfo, color = Color(0xFF89909D), style = MaterialTheme.typography.labelSmall)
        Spacer(Modifier.height(8.dp))
    }
}

private suspend fun runPinnedViewerSession(
    host: String,
    port: Int,
    fingerprint: String,
    pairingCode: String,
    deviceName: String,
    onSocket: (SSLSocket) -> Unit,
    onStatus: (String) -> Unit,
    onInputSender: ((JSONObject) -> Unit) -> Unit,
    onFrame: (ImageBitmap, Int) -> Unit
) = withContext(Dispatchers.IO) {
    val expectedFingerprint = fingerprint.filter { it.isLetterOrDigit() }.uppercase()
    if (expectedFingerprint.length != 64)
        throw IllegalArgumentException("Enter a 64-character SHA-256 fingerprint.")

    val trustManager = object : X509TrustManager {
        override fun checkClientTrusted(chain: Array<X509Certificate>, authType: String) {
            throw CertificateException("Client certificates are not accepted.")
        }

        override fun checkServerTrusted(chain: Array<X509Certificate>, authType: String) {
            if (chain.isEmpty())
                throw CertificateException("The host did not present a certificate.")
            val digest = MessageDigest.getInstance("SHA-256").digest(chain[0].encoded)
            val actual = digest.joinToString("") { "%02X".format(it) }
            val expectedBytes = expectedFingerprint.toByteArray(Charsets.US_ASCII)
            val actualBytes = actual.toByteArray(Charsets.US_ASCII)
            if (!MessageDigest.isEqual(expectedBytes, actualBytes))
                throw CertificateException("Host certificate fingerprint does not match.")
        }

        override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
    }

    val context = SSLContext.getInstance("TLS")
    context.init(null, arrayOf(trustManager), SecureRandom())
    val socket = context.socketFactory.createSocket() as SSLSocket

    try {
        socket.connect(InetSocketAddress(host, port), 10000)
        socket.enabledProtocols = socket.supportedProtocols.filter { it == "TLSv1.2" || it == "TLSv1.3" }.toTypedArray()
        socket.startHandshake()
        withContext(Dispatchers.Main) {
            onSocket(socket)
            onStatus("TLS verified. Waiting for approval on the Windows host.")
        }

        val output = DataOutputStream(socket.outputStream)
        val outputLock = Any()
        val request = JSONObject()
            .put("Type", "pair")
            .put("ProtocolVersion", 1)
            .put("DeviceName", deviceName.take(80))
            .put("DeviceId", java.util.UUID.randomUUID().toString().replace("-", ""))
            .put("RequestedPermission", "RemoteControl")
            .put("PairingCode", pairingCode.take(32))
            .toString()
            .toByteArray(Charsets.UTF_8)

        if (request.size !in 1..16384)
            throw IOException("Invalid pairing request size.")
        output.writeInt(request.size)
        output.write(request)
        output.flush()

        val input = DataInputStream(socket.inputStream)
        val responseLength = input.readInt()
        if (responseLength !in 1..16384)
            throw IOException("Invalid host response size.")
        val responseBytes = ByteArray(responseLength)
        input.readFully(responseBytes)
        val response = JSONObject(String(responseBytes, Charsets.UTF_8))
        val responseStatus = response.optString("Status")
        val responseDetail = response.optString("Detail")
        if (responseStatus != "approved")
            throw IOException("Host rejected the request: $responseDetail")

        withContext(Dispatchers.Main) {
            onStatus("Connected securely. Touch control is active only if the host approved it.")
            onInputSender { message ->
                val bytes = message.toString().toByteArray(Charsets.UTF_8)
                if (bytes.size in 1..16384) {
                    synchronized(outputLock) {
                        output.writeInt(bytes.size)
                        output.write(bytes)
                        output.flush()
                    }
                }
            }
        }

        while (currentCoroutineContext().isActive) {
            val frameLength = input.readInt()
            if (frameLength !in 1..(4 * 1024 * 1024))
                throw IOException("Invalid screen frame size.")
            val frameBytes = ByteArray(frameLength)
            input.readFully(frameBytes)
            val bitmap = BitmapFactory.decodeByteArray(frameBytes, 0, frameBytes.size)
                ?: throw IOException("The host sent an unreadable screen frame.")
            withContext(Dispatchers.Main) {
                onFrame(bitmap.asImageBitmap(), frameLength)
            }
        }
    } finally {
        socket.close()
    }
}
