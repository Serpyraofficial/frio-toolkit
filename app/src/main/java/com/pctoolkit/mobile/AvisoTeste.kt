package com.pctoolkit.mobile

import android.app.AlarmManager
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent

/** Reconquista: quem testou o Pro e nao comprou recebe um empurrao com desconto (cupom VOLTA10). */
object AvisoTeste {
    private const val DIA = 86_400_000L
    private const val MIN = 60_000L

    fun agendar(ctx: Context) {
        val am = ctx.getSystemService(AlarmManager::class.java) ?: return
        val pi = PendingIntent.getBroadcast(ctx, 78, Intent(ctx, AvisoTesteReceiver::class.java).setPackage(ctx.packageName), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        am.cancel(pi)
        if (!Licenca.winbackTeste()) return
        val fim = Store.str("lic_teste_ate").toLongOrNull() ?: return
        val agora = System.currentTimeMillis()
        // meia hora depois do teste acabar, depois em 2 e 7 dias (o primeiro que ainda esta no futuro)
        val quando = listOf(fim + 40 * MIN, fim + 2 * DIA, fim + 7 * DIA).firstOrNull { it > agora + MIN } ?: return
        try { am.set(AlarmManager.RTC, quando, pi) } catch (e: Exception) { }
    }
}

class AvisoTesteReceiver : BroadcastReceiver() {
    override fun onReceive(c: Context, i: Intent) {
        if (!Licenca.winbackTeste()) return
        val nm = c.getSystemService(NotificationManager::class.java) ?: return
        nm.createNotificationChannel(NotificationChannel("pro", "Assinatura Pro", NotificationManager.IMPORTANCE_DEFAULT))
        val abrir = PendingIntent.getActivity(c, 4, Intent(c, MainActivity::class.java).putExtra("pro", true).putExtra("cupom", "VOLTA10").addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        val txt = "Gostou do teste? Libere o Pro com 10% de desconto: o cupom VOLTA10 ja vai colocado. Botoes no jogo, Tuner, Mira e Modo Frio sem limite."
        try {
            nm.notify(7071, Notification.Builder(c, "pro").setSmallIcon(R.drawable.ic_chave).setContentTitle("Volte ao Pro com desconto").setContentText(txt)
                .setStyle(Notification.BigTextStyle().bigText(txt)).setContentIntent(abrir).setAutoCancel(true).setColor(T.amarelo).build())
        } catch (e: Exception) { }
        AvisoTeste.agendar(c)   // agenda o proximo empurrao, se ainda estiver na janela
    }
}
