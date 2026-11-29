package com.pctoolkit.mobile

/**
 * Ping por servidor de jogo: mede a latencia ate datacenters de cada regiao
 * (aproximacao honesta do ping que o jogador teria nos servidores de la) e
 * aponta a melhor regiao para escolher nos jogos.
 */
object PingServidores {
    private val regioes = listOf(
        "Brasil (São Paulo)" to "ec2.sa-east-1.amazonaws.com",
        "EUA Leste (Virgínia)" to "ec2.us-east-1.amazonaws.com",
        "EUA Oeste (Califórnia)" to "ec2.us-west-1.amazonaws.com",
        "Europa (Irlanda)" to "ec2.eu-west-1.amazonaws.com",
        "Ásia (Tóquio)" to "ec2.ap-northeast-1.amazonaws.com"
    )

    fun executar(con: Console) {
        if (!Pro.exigir(con, "Ping por servidor de jogo")) return
        con.titulo("Ping por servidor de jogo")
        con.linha("Mede a latência até datacenters em cada região. É uma boa prévia do ping que você teria nos servidores de lá.", T.texto2)
        con.linha("")
        val res = ArrayList<Pair<String, Rede.Ping?>>()
        for ((nome, host) in regioes) {
            if (con.cancelado) return
            con.linha("Testando $nome…", T.texto3)
            val p = try { Rede.medirPing(host, 8) } catch (e: Exception) { null }
            res.add(nome to p)
            if (p != null) {
                val c = when { p.media <= 60 -> T.verde; p.media <= 120 -> T.amarelo; else -> T.vermelho }
                con.linha("${nome}: ${p.media.toInt()} ms · oscilação ${p.jitter.toInt()} ms · perda ${p.perda}%", c)
            } else con.linha("✕  ${nome}: sem resposta", T.vermelho)
        }
        con.linha("")
        val bons = res.mapNotNull { r -> r.second?.let { r.first to it } }.sortedBy { it.second.media }
        if (bons.isEmpty()) { con.aviso("Não consegui medir agora. Confira a internet e tente de novo."); return }
        con.subtitulo("Sua melhor região")
        val melhor = bons.first()
        con.ok("${melhor.first} — ${melhor.second.media.toInt()} ms")
        con.info("Nos jogos, escolha os servidores dessa região para o menor atraso.")
        if (bons.size > 1) {
            val pior = bons.last()
            con.info("A mais distante foi ${pior.first} (${pior.second.media.toInt()} ms) — evite servidores de lá.")
        }
        if (melhor.second.media > 120) con.aviso("Mesmo a melhor região está alta. Pode ser a sua internet agora: teste em “Rede para jogos > Teste de conexão”.")
    }
}
