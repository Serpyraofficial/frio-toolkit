package com.pctoolkit.mobile

import android.app.ActivityManager
import android.content.Context
import android.os.Build
import org.json.JSONArray
import org.json.JSONObject

/**
 * Suporte ao vivo: o cliente pede ajuda, o dono "entra" (com permissao do cliente) e
 * dispara as proprias ferramentas do app aqui no aparelho, enquanto o cliente acompanha
 * e confirma cada passo. Nao controla a tela e nao usa Acessibilidade: so roda o que o
 * app ja sabe fazer. Conversa com o servidor pelas rotas de suporte.
 */
object SuporteVivo {
    private fun codigo() = Licenca.codigo()

    private val TEXTO_PERMISSAO =
        "O canal de suporte atendeu ao seu pedido e está solicitando permissão para acessar o seu dispositivo para resolver o problema. Você permite a entrada?"

    fun abrir(con: Console) {
        con.titulo("Falar com o suporte")
        if (codigo().isEmpty()) { con.aviso("Abra o app normalmente uma vez para gerar o código do aparelho e tente de novo."); return }
        // ja existe um atendimento em andamento? retoma em vez de abrir outro
        val atual = estado()
        val st = atual?.optString("status") ?: "nenhum"
        if (st == "aberto" || st == "chamando" || st == "ativo") {
            con.linha("Você já tem um pedido de suporte em andamento. Vou te reconectar.", T.texto2)
            sessao(con)
            return
        }
        con.linha("Conte o que está acontecendo. O seu pedido chega direto para a gente. Com a sua permissão, o suporte roda as correções do app aqui no seu aparelho enquanto você acompanha. Você confirma cada passo e encerra quando quiser.", T.texto2)
        val msg = con.texto("O que está acontecendo?", "Ex.: o jogo trava, o FPS caiu, não ativa o Pro…") ?: return
        if (msg.isBlank()) { con.aviso("Escreva o que está acontecendo para a gente poder ajudar."); return }
        con.linha("Enviando o pedido…", T.texto2)
        val corpo = JSONObject().put("codigo", codigo()).put("plataforma", "android")
            .put("modelo", (Build.MANUFACTURER + " " + Build.MODEL).take(40)).put("versao", BuildConfig.VERSION_NAME)
            .put("android", Build.VERSION.SDK_INT.toString()).put("mensagem", msg).put("pro", Licenca.ativo())
        val (code, _) = Servidor.http("POST", "/suporte/pedir", corpo.toString())
        if (code !in 200..299) { con.erro("Não consegui enviar agora. Confira a internet e tente de novo."); return }
        con.ok("Pedido enviado! Fique nesta tela: assim que o suporte atender, aparece aqui. Para sair, é só voltar.")
        sessao(con)
    }

    // -------- a sessao em si (roda na thread da tarefa; volta/encerra pelo botao Voltar) --------
    private fun sessao(con: Console) {
        var chatVistos = 0
        var pediuPermissao = false
        var piloto = false
        var ocioso = 0
        val feitas = HashSet<String>()
        try {
            while (!con.cancelado) {
                val o = estado()
                if (o == null) { Thread.sleep(3000); continue }
                val status = o.optString("status")
                if (status == "nenhum" || status == "encerrado") { con.linha(""); con.ok("Suporte encerrado. Obrigado!"); return }
                piloto = o.optBoolean("piloto", piloto)

                var algo = false
                // mensagens do suporte
                val chat = o.optJSONArray("chat") ?: JSONArray()
                while (chatVistos < chat.length()) {
                    val c = chat.getJSONObject(chatVistos); chatVistos++
                    if (c.optString("de") == "dono") { con.linha("Suporte: " + c.optString("texto"), T.azul); algo = true }
                }

                // o suporte pediu para entrar: a permissao e sempre do cliente
                if (status == "chamando" && !pediuPermissao) {
                    pediuPermissao = true; algo = true
                    val sim = con.ask(TEXTO_PERMISSAO, "Sim, permito que o suporte me ajude", "Não, não permito que o suporte me ajude", importante = true)
                    responder("", if (sim) "permitir" else "negar")
                    if (!sim) { con.aviso("Você não permitiu. O suporte não vai acessar o seu aparelho."); return }
                    con.ok("Pronto! O suporte está conectado. Fique de olho: cada correção pede a sua confirmação.")
                    if (con.ask("Quer deixar o suporte resolver sem confirmar item por item durante este atendimento? Você pode encerrar quando quiser.", "Pode resolver", "Vou confirmar cada um", importante = true)) {
                        piloto = true; responder(JSONObject().put("piloto", true), "piloto")
                    }
                }
                if (status == "negado") return

                // o suporte quer rodar uma correcao
                val pend = o.optJSONObject("pendente")
                if (pend != null && status == "ativo") {
                    val id = pend.optString("id")
                    if (id.isNotEmpty() && !feitas.contains(id)) {
                        feitas.add(id); algo = true; ocioso = 0
                        val rotulo = pend.optString("rotulo"); val acao = pend.optString("acao"); val arg = pend.optString("arg")
                        val ok = piloto || con.ask("O suporte quer executar: " + rotulo + ". Permitir?", "Permitir", "Agora não", importante = true)
                        if (!ok) { con.aviso("Você não permitiu esta ação."); reportar(id, true, "o cliente não permitiu") }
                        else {
                            con.subtitulo("▶ " + rotulo)
                            val res = rodar(con, acao, arg)
                            con.ok("Feito. O suporte foi avisado.")
                            reportar(id, false, res)
                        }
                        continue
                    }
                }

                // ocioso: de vez em quando, oferece escrever ou encerrar (sem travar o acompanhamento)
                if (!algo && status == "ativo") {
                    ocioso++
                    if (ocioso >= 6) {
                        ocioso = 0
                        when (con.escolher("Suporte conectado", listOf("Continuar acompanhando", "Escrever para o suporte", "Encerrar o atendimento"))) {
                            1 -> { val t = con.texto("Escrever para o suporte", "Sua mensagem") ?: ""; if (t.isNotBlank()) { con.linha("Você: $t", T.verde); responder(JSONObject().put("texto", t.take(500)), "chat") } }
                            2 -> { responder("", "encerrar"); con.ok("Atendimento encerrado. Obrigado!"); return }
                        }
                        continue
                    }
                } else ocioso = 0
                Thread.sleep(3000)
            }
        } finally {
            if (con.cancelado) try { responder("", "encerrar") } catch (e: Throwable) { }
        }
    }

    // -------- correcoes que o suporte pode disparar (so o que o app ja faz, com confirmacao) --------
    private fun rodar(con: Console, acao: String, arg: String): String = try {
        when (acao) {
            "diagnostico" -> diagnostico(con)
            "limpeza" -> { comAuto { Limpeza.rapida(con, false) }; "Limpeza rápida concluída." }
            "raiox" -> { comAuto { RaioX.executar(con) }; "Raio-X e correções aplicados." }
            "otimizar" -> { comAuto { Fps.otimizar(con) }; "Otimização para jogos concluída." }
            "ram" -> { comAuto { Fps.liberarRam(con) }; "Memória liberada." }
            "dns" -> { comAuto { Rede.dns(con) }; "DNS testado/ajustado." }
            "rede" -> { comAuto { Rede.testeCompleto(con) }; "Teste de conexão concluído." }
            "temp" -> { comAuto { Temperatura.diagnostico(con) }; "Diagnóstico de temperatura concluído." }
            else -> "Esta correção não existe neste app."
        }
    } catch (e: Throwable) { con.erro("Não consegui concluir: " + (e.message ?: "")); "Deu erro: " + (e.message ?: "sem detalhe") }

    /** Roda com as confirmacoes no automatico (so os passos importantes, como apagar, ainda perguntam). */
    private inline fun comAuto(bloco: () -> Unit) {
        val prev = Store.str("modo_conf", "auto")
        Store.putStr("modo_conf", "auto")
        try { bloco() } finally { Store.putStr("modo_conf", prev) }
    }

    private fun diagnostico(con: Console): String {
        val sb = StringBuilder()
        try {
            sb.append("Aparelho: ${Build.MANUFACTURER} ${Build.MODEL}\n")
            sb.append("Android ${Build.VERSION.RELEASE} (SDK ${Build.VERSION.SDK_INT})\n")
            sb.append("App: ${BuildConfig.VERSION_NAME} · Pro: ${if (Licenca.ativo()) "sim" else "não"}\n")
            val am = PcApp.ctx.getSystemService(Context.ACTIVITY_SERVICE) as ActivityManager
            val mi = ActivityManager.MemoryInfo(); am.getMemoryInfo(mi)
            sb.append(String.format(java.util.Locale("pt", "BR"), "Memória: %.1f de %.1f GB livres\n", mi.availMem / 1e9, mi.totalMem / 1e9))
            try {
                val st = android.os.StatFs(android.os.Environment.getDataDirectory().path)
                sb.append(String.format(java.util.Locale("pt", "BR"), "Armazenamento: %.0f de %.0f GB livres\n", st.availableBytes / 1e9, st.totalBytes / 1e9))
            } catch (e: Throwable) { }
            sb.append("Modo completo (Shizuku/ADB): ${if (Priv.permitido()) "ligado" else "desligado"}\n")
        } catch (e: Throwable) { sb.append("(não consegui ler alguns dados)\n") }
        val txt = sb.toString().trim()
        con.titulo("Diagnóstico")
        txt.lines().forEach { con.linha(it) }
        return txt
    }

    // -------- servidor --------
    private fun estado(): JSONObject? {
        return try {
            val (code, t) = Servidor.http("GET", "/suporte/estado?codigo=" + codigo(), null)
            if (code in 200..299) JSONObject(t) else null
        } catch (e: Throwable) { null }
    }

    private fun responder(extra: JSONObject, op: String): Boolean {
        return try {
            extra.put("op", op).put("codigo", codigo())
            val (code, _) = Servidor.http("POST", "/suporte/responder", extra.toString())
            code in 200..299
        } catch (e: Throwable) { false }
    }
    private fun responder(ignore: String, op: String) = responder(JSONObject(), op)
    private fun reportar(id: String, negado: Boolean, texto: String) {
        responder(JSONObject().put("id", id).put("negado", negado).put("resultado", texto.take(2000)), "resultado")
    }
}
