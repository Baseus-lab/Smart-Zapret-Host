// GPL-3.0
package io.github.dovecoteescapee.byedpi

import android.content.Context
import android.net.*
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicBoolean

internal object BypassGroups {
    val groups = linkedMapOf(
        "Банки" to listOf("ru.sberbankmobile","com.idamob.tinkoff.android","ru.vtb24.mobilebanking.android"),
        "Госуслуги" to listOf("ru.rostel","ru.mos.app"),
        "Маркетплейсы" to listOf("ru.ozon.app.android","com.wildberries.ru","ru.beru.android"),
        "Игры" to listOf("com.roblox.client","com.mojang.minecraftpe","com.supercell.brawlstars"),
        "Локальная сеть · Android 13+" to emptyList())
    fun selected(c:Context)=c.getSharedPreferences("appearance",0).getStringSet("outside",emptySet()).orEmpty().toSet()
    fun apply(c:Context,b:VpnService.Builder,only:Boolean) {
        for(name in selected(c)){
            if(!only) for(pkg in groups[name].orEmpty()) {
                try { b.addDisallowedApplication(pkg) } catch (_:android.content.pm.PackageManager.NameNotFoundException) {}
            }
            if(name==groups.keys.last() && android.os.Build.VERSION.SDK_INT>=33)
                for(prefix in listOf("10.0.0.0/8","172.16.0.0/12","192.168.0.0/16","169.254.0.0/16","fc00::/7","fe80::/10"))
                    b.excludeRoute(IpPrefix(java.net.InetAddress.getByName(prefix.substringBefore('/')),prefix.substringAfter('/').toInt()))
        }
    }
}

// One foreground sweep at a time. Close active transports off the UI thread.
internal class ProbeEpoch(c:Context):ConnectivityManager.NetworkCallback(),AutoCloseable {
    private val cm=c.getSystemService(ConnectivityManager::class.java)
    private val first=cm.activeNetwork
    private val changed=AtomicBoolean(false)
    private val active=ConcurrentHashMap<Any,()->Unit>()
    fun stale()=changed.get() || first!=cm.activeNetwork
    fun watch(handle:Any, close:()->Unit) {
        active[handle]=close
        if(stale()){active.remove(handle); runCatching(close); throw java.io.InterruptedIOException()}
    }
    fun done(handle:Any){active.remove(handle)}
    private fun abort(){
        if(changed.compareAndSet(false,true)) active.values.toList().forEach { runCatching(it) }
    }
    override fun onAvailable(network:Network){if(network!=first)abort()}
    override fun onLost(network:Network){if(network==first)abort()}
    init { cm.registerDefaultNetworkCallback(this); current=this }
    override fun close(){
        if(current===this)current=null
        runCatching { cm.unregisterNetworkCallback(this) }
        abort()
    }
    companion object { @Volatile var current:ProbeEpoch?=null }
}
