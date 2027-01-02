// GPL-3.0
package io.github.dovecoteescapee.byedpi

import android.content.Context
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import android.net.RouteInfo
import android.os.Build
import java.net.Inet4Address
import java.net.Inet6Address

object AndroidPath {
    fun read(context: Context): Routes? = runCatching {
        val cm = context.getSystemService(ConnectivityManager::class.java)
        val network = cm.activeNetwork ?: return null
        val caps = cm.getNetworkCapabilities(network) ?: return null
        // Never infer address support from another VPN's virtual addresses.
        if (!caps.hasCapability(NetworkCapabilities.NET_CAPABILITY_NOT_VPN) ||
            !caps.hasCapability(NetworkCapabilities.NET_CAPABILITY_INTERNET) ||
            caps.hasTransport(NetworkCapabilities.TRANSPORT_VPN)) return null
        val link = cm.getLinkProperties(network) ?: return null
        val addresses = link.linkAddresses.map { it.address }.filterNot {
            it.isLinkLocalAddress || it.isLoopbackAddress || it.isMulticastAddress || it.isAnyLocalAddress
        }
        val defaults = link.routes.filter {
            it.isDefaultRoute && (Build.VERSION.SDK_INT < 33 || it.type == RouteInfo.RTN_UNICAST)
        }.map { it.destination.address }
        val facts = Routes(addresses.any { it is Inet4Address }, defaults.any { it is Inet4Address },
            addresses.any { it is Inet6Address }, defaults.any { it is Inet6Address },
            Build.VERSION.SDK_INT >= 30 && link.nat64Prefix != null,
            link.dnsServers.isNotEmpty() && link.dnsServers.all { it is Inet6Address })
        facts.takeIf { network == cm.activeNetwork }
    }.getOrNull()
}
