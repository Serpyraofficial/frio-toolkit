package com.pctoolkit.mobile

import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.drawable.GradientDrawable
import android.net.Uri
import android.text.TextUtils
import android.view.Gravity
import android.view.View
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import org.json.JSONObject
import java.io.File
import java.net.HttpURLConnection
import java.net.URL

/**
 * Biblioteca: o dono publica itens (capa + link de download) pelo painel; o app mostra a
 * prateleira com as capas e abre o link que o dono colocou. Conteudo e de responsabilidade
 * do dono (coisas que ele pode distribuir). O app so lista e abre o link.
 */
object Biblioteca {
    class Parte(val nome: String, val url: String)
    class Item(
        val id: String, val titulo: String, val descricao: String, val categoria: String,
        val cats: List<String>, val tamanho: String, val versao: String, val link: String,
        val partes: List<Parte>, val capa: String, val atualizadoEm: String,
        var downloads: Int, var curtidas: Int, val destaque: Boolean
    )

    @Volatile var itens: List<Item>? = null
    @Volatile var categorias: List<String> = emptyList()
    @Volatile var recado: String = ""
    @Volatile var erro: String = ""
    var filtro: String = ""   // "" = Tudo; "__outros__" = sem categoria; "__meus__" = baixados; senão o nome
    var busca: String = ""
    var ordem: String = "recentes"   // recentes | baixados | az
    private val memoria = HashMap<String, Bitmap>()

    fun curtiu(id: String) = Store.str("bib_curtidos").split(",").contains(id)
    fun marcarCurtiu(id: String, sim: Boolean) {
        val l = Store.str("bib_curtidos").split(",").filter { it.isNotEmpty() && it != id }.toMutableList()
        if (sim) l.add(id)
        Store.putStr("bib_curtidos", l.joinToString(","))
    }
    fun meus(): List<String> = Store.str("bib_meus").split(",").filter { it.isNotEmpty() }
    fun marcarBaixou(id: String) {
        val l = meus().filter { it != id }.toMutableList(); l.add(0, id)
        Store.putStr("bib_meus", l.take(200).joinToString(","))
    }

    fun carregar(onPronto: () -> Unit) {
        Thread {
            try {
                val (code, txt) = Servidor.http("GET", "/biblioteca", null)
                if (code == 200) {
                    val raiz = JSONObject(txt)
                    val cats = ArrayList<String>()
                    raiz.optJSONArray("categorias")?.let { for (k in 0 until it.length()) it.optString(k).takeIf { s -> s.isNotEmpty() }?.let { s -> cats.add(s) } }
                    categorias = cats
                    recado = raiz.optString("recado")
                    val arr = raiz.optJSONArray("itens")
                    val l = ArrayList<Item>()
                    if (arr != null) for (i in 0 until arr.length()) {
                        val o = arr.getJSONObject(i)
                        val link = o.optString("link")
                        val partes = ArrayList<Parte>()
                        val pa = o.optJSONArray("partes")
                        if (pa != null) for (j in 0 until pa.length()) {
                            val po = pa.optJSONObject(j) ?: continue
                            val u = po.optString("url")
                            if (u.isNotEmpty()) partes.add(Parte(po.optString("nome"), u))
                        }
                        if (partes.isEmpty() && link.isNotEmpty()) partes.add(Parte("", link))
                        val cs = ArrayList<String>()
                        o.optJSONArray("cats")?.let { for (k in 0 until it.length()) it.optString(k).takeIf { s -> s.isNotEmpty() }?.let { s -> cs.add(s) } }
                        val categoria = o.optString("categoria")
                        if (cs.isEmpty() && categoria.isNotEmpty()) cs.add(categoria)
                        l.add(
                            Item(
                                o.optString("id"), o.optString("titulo"), o.optString("descricao"),
                                categoria, cs, o.optString("tamanho"), o.optString("versao"),
                                link, partes, o.optString("capa"), o.optString("atualizadoEm"),
                                o.optInt("downloads"), o.optInt("curtidas"), o.optBoolean("destaque")
                            )
                        )
                    }
                    itens = l; erro = ""
                } else {
                    itens = emptyList(); erro = "Não consegui carregar agora (erro $code)."
                }
            } catch (e: Exception) {
                itens = emptyList(); erro = "Sem conexão agora. Verifique a internet e tente de novo."
            }
            onPronto()
        }.start()
    }

    private fun urlCapa(c: String): String = if (c.startsWith("/")) Vendedor.SERVIDOR.trimEnd('/') + c else c

    fun capa(iv: ImageView, ctx: Context, url: String) {
        if (url.isBlank()) return
        memoria[url]?.let { iv.setImageBitmap(it); return }
        val dir = File(ctx.cacheDir, "bibcapas"); dir.mkdirs()
        val f = File(dir, Integer.toHexString(url.hashCode()) + ".img")
        Thread {
            try {
                var bytes: ByteArray? = if (f.exists() && f.length() > 0) f.readBytes() else null
                if (bytes == null) {
                    val c = URL(urlCapa(url)).openConnection() as HttpURLConnection
                    c.connectTimeout = 12000; c.readTimeout = 15000
                    if (c.responseCode == 200) {
                        bytes = c.inputStream.use { it.readBytes() }
                        try { f.writeBytes(bytes!!) } catch (e: Exception) { }
                    }
                    c.disconnect()
                }
                val b = bytes
                if (b != null) {
                    val op = BitmapFactory.Options(); op.inSampleSize = 2
                    val bmp = BitmapFactory.decodeByteArray(b, 0, b.size, op)
                    if (bmp != null) {
                        memoria[url] = bmp
                        (ctx as? MainActivity)?.runOnUiThread { iv.setImageBitmap(bmp) }
                    }
                }
            } catch (e: Exception) { }
        }.start()
    }

    /** 0 = já visto, 1 = novo (nunca visto), 2 = atualizado desde a última vez. */
    fun estado(it: Item): Int {
        val visto = Store.str("bib_visto_" + it.id)
        val atual = it.versao + "|" + it.atualizadoEm
        return if (visto.isEmpty()) 1 else if (visto != atual) 2 else 0
    }

    fun marcarVisto(it: Item) { Store.putStr("bib_visto_" + it.id, it.versao + "|" + it.atualizadoEm) }

    /** quantos itens tem algo novo desde a ultima vez que o usuario olhou. */
    fun novidades(): Int = itens?.count { estado(it) != 0 } ?: Store.int("bib_novidades", 0)

    fun registrarBaixou(id: String) { Thread { try { Servidor.http("POST", "/biblioteca/baixou", JSONObject().put("id", id).toString()) } catch (e: Exception) { } }.start() }
    fun registrarCurtir(id: String, sim: Boolean) { Thread { try { Servidor.http("POST", if (sim) "/biblioteca/curtir" else "/biblioteca/descurtir", JSONObject().put("id", id).toString()) } catch (e: Exception) { } }.start() }
    fun reportar(id: String, parte: String) { Thread { try { Servidor.http("POST", "/biblioteca/reportar", JSONObject().put("id", id).put("parte", parte).toString()) } catch (e: Exception) { } }.start() }

    private val paleta = intArrayOf(0xFF2A4A7A.toInt(), 0xFF4A2A66.toInt(), 0xFF1C5A42.toInt(), 0xFF6A3A1A.toInt(), 0xFF3A2A6A.toInt(), 0xFF1A4A5A.toInt())
    private fun escurecer(c: Int): Int {
        val a = (c ushr 24) and 0xFF; val r = ((c ushr 16) and 0xFF) * 6 / 10; val g = ((c ushr 8) and 0xFF) * 6 / 10; val b = (c and 0xFF) * 6 / 10
        return (a shl 24) or (r shl 16) or (g shl 8) or b
    }
    private fun corDoTitulo(t: String): Int { var h = 0; for (ch in t) h = h * 31 + ch.code; return paleta[Math.floorMod(h, paleta.size)] }

    /** Caixa de capa: imagem quando tem, senao um placeholder com a inicial e cor da marca. */
    fun capaBox(ctx: Context, it: Item, wDp: Int, hDp: Int): View {
        val w = Ui.dp(ctx, wDp); val h = Ui.dp(ctx, hDp)
        if (it.capa.isNotEmpty()) {
            val iv = ImageView(ctx); iv.scaleType = ImageView.ScaleType.CENTER_CROP
            iv.background = Ui.forma(ctx, 0xFF121C30.toInt(), 12, 0); iv.clipToOutline = true
            iv.layoutParams = LinearLayout.LayoutParams(w, h)
            capa(iv, ctx, it.capa)
            return iv
        }
        val cor = corDoTitulo(it.titulo)
        val fr = FrameLayout(ctx)
        fr.background = Ui.gradiente(ctx, cor, escurecer(cor), 12); fr.clipToOutline = true
        fr.layoutParams = LinearLayout.LayoutParams(w, h)
        val tv = Ui.texto(ctx, it.titulo.trim().take(1).uppercase().ifEmpty { "?" }, hDp * 0.42f, 0xCCFFFFFF.toInt(), Ui.negrito)
        val lp = FrameLayout.LayoutParams(FrameLayout.LayoutParams.WRAP_CONTENT, FrameLayout.LayoutParams.WRAP_CONTENT); lp.gravity = Gravity.CENTER
        fr.addView(tv, lp)
        return fr
    }
}

fun MainActivity.telaBiblioteca() {
    Relatorio.evento("biblioteca")
    val col = coluna()
    col.addView(barraTopo("Biblioteca", "Jogos e arquivos para baixar"))

    if (!Pro.ativo()) {
        val v = Ui.vertical(this)
        v.setPadding(Ui.dp(this, 18), Ui.dp(this, 20), Ui.dp(this, 18), Ui.dp(this, 20))
        v.background = Ui.gradiente(this, 0xFF0F2A22.toInt(), 0xFF101C30.toInt(), 20)
        v.addView(Ui.texto(this, "A Biblioteca é do SerpyraToolkit Pro", 17f, T.texto, Ui.negrito))
        val t = Ui.texto(this, "Assine o Pro para baixar os jogos e arquivos da biblioteca. A partir de ${Vendedor.PARTIR_TXT} por mês, com teste grátis.", 13.5f, T.texto2)
        t.setPadding(0, Ui.dp(this, 8), 0, Ui.dp(this, 4)); v.addView(t)
        v.addView(Ui.botao(this, "Ver o Pro", T.verde, true) { abrirTelaAtual { telaPro() } }, Ui.linhaLp(this, 12, 0))
        col.addView(v, Ui.linhaLp(this, 6, 0))
        setContentView(raiz(col)); return
    }

    val lista = Biblioteca.itens
    if (lista == null) {
        col.addView(Ui.texto(this, "Carregando…", 14f, T.texto2))
        Biblioteca.carregar { runOnUiThread { if (!isFinishing) abrirTelaAtual { telaBiblioteca() } } }
        setContentView(raiz(col)); return
    }
    if (lista.isEmpty()) {
        val v = Ui.vertical(this)
        v.setPadding(Ui.dp(this, 16), Ui.dp(this, 22), Ui.dp(this, 16), Ui.dp(this, 22))
        v.background = Ui.forma(this, T.surface, 18, T.outline)
        v.addView(Ui.texto(this, if (Biblioteca.erro.isNotEmpty()) Biblioteca.erro else "Ainda não tem nada aqui. Volte mais tarde.", 14f, T.texto2))
        v.addView(Ui.botao(this, "Atualizar", T.verde, false) { Biblioteca.itens = null; abrirTelaAtual { telaBiblioteca() } }, Ui.linhaLp(this, 12, 0))
        col.addView(v, Ui.linhaLp(this, 6, 0))
        setContentView(raiz(col)); return
    }

    // recado do dono
    if (Biblioteca.recado.isNotEmpty()) {
        val rc = Ui.texto(this, "📢  " + Biblioteca.recado, 13f, T.texto)
        rc.setPadding(Ui.dp(this, 14), Ui.dp(this, 12), Ui.dp(this, 14), Ui.dp(this, 12))
        rc.background = Ui.forma(this, 0xFF14240E.toInt(), 14, T.verde)
        col.addView(rc, Ui.linhaLp(this, 0, 12))
    }

    // busca por nome
    val busca = EditText(this)
    busca.hint = "Buscar jogo ou arquivo…"
    busca.setText(Biblioteca.busca)
    busca.setSelection(Biblioteca.busca.length)
    busca.inputType = android.text.InputType.TYPE_CLASS_TEXT
    busca.maxLines = 1
    busca.setTextColor(T.texto); busca.setHintTextColor(T.texto3)
    busca.background = Ui.forma(this, T.surface, 14, T.outline)
    busca.setPadding(Ui.dp(this, 14), Ui.dp(this, 12), Ui.dp(this, 14), Ui.dp(this, 12))
    col.addView(busca, Ui.linhaLp(this, 0, 10))

    // adicionados recentemente (so quando nao esta buscando)
    val recentes = lista.sortedByDescending { it.atualizadoEm }.take(10)
    if (recentes.size >= 3 && Biblioteca.busca.isEmpty() && Biblioteca.filtro.isEmpty()) {
        col.addView(Ui.secao(this, "Adicionados recentemente"))
        val fila = Ui.horizontal(this); fila.gravity = Gravity.TOP
        for (it in recentes) {
            val cell = Ui.vertical(this)
            cell.addView(Biblioteca.capaBox(this, it, 104, 140))
            val nm = Ui.texto(this, it.titulo, 11.5f, T.texto2, Ui.medio); nm.maxLines = 1; nm.ellipsize = TextUtils.TruncateAt.END
            val lpn = LinearLayout.LayoutParams(Ui.dp(this, 104), LinearLayout.LayoutParams.WRAP_CONTENT); lpn.topMargin = Ui.dp(this, 6)
            cell.addView(nm, lpn)
            cell.isClickable = true; val a2 = it; cell.setOnClickListener { abrirTela { telaBibliotecaDetalhe(a2) } }
            fila.addView(cell); fila.addView(Ui.espaco(this, 10, 1))
        }
        val sc2 = android.widget.HorizontalScrollView(this); sc2.isHorizontalScrollBarEnabled = false; sc2.addView(fila)
        col.addView(sc2, Ui.linhaLp(this, 0, 12))
    }

    // filtros por categoria (+ Meus downloads)
    val comItens = Biblioteca.categorias.filter { c -> lista.any { it.cats.contains(c) } }
    val temOutros = lista.any { item -> item.cats.isEmpty() || item.cats.none { it in Biblioteca.categorias } }
    run {
        val fila = Ui.horizontal(this); fila.gravity = Gravity.CENTER_VERTICAL
        fila.addView(chipFiltro("Tudo", "", Biblioteca.filtro == ""))
        if (Biblioteca.meus().isNotEmpty()) { fila.addView(Ui.espaco(this, 8, 1)); fila.addView(chipFiltro("Meus downloads", "__meus__", Biblioteca.filtro == "__meus__")) }
        for (c in comItens) { fila.addView(Ui.espaco(this, 8, 1)); fila.addView(chipFiltro(c, c, Biblioteca.filtro == c)) }
        if (temOutros) { fila.addView(Ui.espaco(this, 8, 1)); fila.addView(chipFiltro("Outros", "__outros__", Biblioteca.filtro == "__outros__")) }
        val sc = android.widget.HorizontalScrollView(this); sc.isHorizontalScrollBarEnabled = false; sc.addView(fila)
        col.addView(sc, Ui.linhaLp(this, 0, 10))
    }

    // ordenar
    run {
        val fila = Ui.horizontal(this); fila.gravity = Gravity.CENTER_VERTICAL
        for ((v, rot) in listOf("recentes" to "Recentes", "baixados" to "Mais baixados", "az" to "A–Z")) {
            fila.addView(chipSel(rot, Biblioteca.ordem == v) { Biblioteca.ordem = v; abrirTelaAtual { telaBiblioteca() } }); fila.addView(Ui.espaco(this, 8, 1))
        }
        val sc = android.widget.HorizontalScrollView(this); sc.isHorizontalScrollBarEnabled = false; sc.addView(fila)
        col.addView(sc, Ui.linhaLp(this, 0, 12))
    }

    val listaBox = Ui.vertical(this)
    col.addView(listaBox)
    fun pintar() {
        listaBox.removeAllViews()
        val q = Biblioteca.busca.trim().lowercase()
        val porCat = when {
            Biblioteca.filtro == "__meus__" -> { val m = Biblioteca.meus(); m.mapNotNull { id -> lista.firstOrNull { it.id == id } } }
            Biblioteca.filtro.isEmpty() -> lista
            Biblioteca.filtro == "__outros__" -> lista.filter { item -> item.cats.isEmpty() || item.cats.none { it in Biblioteca.categorias } }
            else -> lista.filter { it.cats.contains(Biblioteca.filtro) }
        }
        var mostrados = if (q.isEmpty()) porCat else porCat.filter {
            it.titulo.lowercase().contains(q) || it.descricao.lowercase().contains(q) || it.cats.any { c -> c.lowercase().contains(q) }
        }
        if (Biblioteca.filtro != "__meus__") mostrados = when (Biblioteca.ordem) {
            "baixados" -> mostrados.sortedByDescending { it.downloads }
            "az" -> mostrados.sortedBy { it.titulo.lowercase() }
            else -> mostrados
        }
        if (mostrados.isEmpty()) listaBox.addView(Ui.texto(this, if (q.isEmpty()) "Nada aqui ainda." else "Nenhum jogo com esse nome.", 14f, T.texto3), Ui.linhaLp(this, 4, 0))
        for (it in mostrados) listaBox.addView(cartaoBiblioteca(it), Ui.linhaLp(this, 0, 12))
    }
    pintar()
    busca.addTextChangedListener(object : android.text.TextWatcher {
        override fun afterTextChanged(s: android.text.Editable?) { Biblioteca.busca = s?.toString() ?: ""; pintar() }
        override fun beforeTextChanged(s: CharSequence?, st: Int, c: Int, a: Int) {}
        override fun onTextChanged(s: CharSequence?, st: Int, b: Int, c: Int) {}
    })

    for (it in lista) Biblioteca.marcarVisto(it)
    Store.putInt("bib_novidades", 0)
    setContentView(raiz(col))
}

private fun MainActivity.chipSel(texto: String, sel: Boolean, onClick: () -> Unit): View {
    val tv = Ui.texto(this, texto, 13.5f, if (sel) 0xFF07081A.toInt() else T.texto2, if (sel) Ui.negrito else Ui.medio)
    tv.setPadding(Ui.dp(this, 15), Ui.dp(this, 9), Ui.dp(this, 15), Ui.dp(this, 9))
    tv.background = Ui.forma(this, if (sel) T.verde else T.surface, 50, if (sel) T.verde else T.outline)
    tv.isClickable = true
    tv.setOnClickListener { onClick() }
    return tv
}

private fun MainActivity.chipFiltro(texto: String, valor: String, sel: Boolean): View {
    val tv = Ui.texto(this, texto, 13.5f, if (sel) 0xFF07081A.toInt() else T.texto2, if (sel) Ui.negrito else Ui.medio)
    tv.setPadding(Ui.dp(this, 15), Ui.dp(this, 9), Ui.dp(this, 15), Ui.dp(this, 9))
    tv.background = Ui.forma(this, if (sel) T.verde else T.surface, 50, if (sel) T.verde else T.outline)
    tv.isClickable = true
    tv.setOnClickListener { Biblioteca.filtro = valor; abrirTelaAtual { telaBiblioteca() } }
    return tv
}

private fun MainActivity.cartaoBiblioteca(it: Biblioteca.Item): View {
    val card = Ui.vertical(this)
    card.background = Ui.forma(this, T.surface, 18, T.outline)
    card.setPadding(Ui.dp(this, 12), Ui.dp(this, 12), Ui.dp(this, 12), Ui.dp(this, 12))

    val linha = Ui.horizontal(this); linha.gravity = Gravity.TOP

    val capaV = Biblioteca.capaBox(this, it, 88, 118)
    (capaV.layoutParams as? LinearLayout.LayoutParams)?.rightMargin = Ui.dp(this, 12)
    linha.addView(capaV)

    val t = Ui.vertical(this)
    val tituloL = Ui.horizontal(this)
    val tituloTxt = (if (it.destaque) "★ " else "") + it.titulo
    tituloL.addView(Ui.texto(this, tituloTxt, 16.5f, T.texto, Ui.negrito), Ui.peso())
    val est = Biblioteca.estado(it)
    if (est != 0) tituloL.addView(Ui.chip(this, if (est == 1) "NOVO" else "ATUALIZADO", if (est == 1) T.verde else T.azul))
    t.addView(tituloL)

    val meta = listOf(it.cats.joinToString(", "), it.tamanho, if (it.versao.isNotEmpty()) "v" + it.versao else "")
        .filter { s -> s.isNotEmpty() }.joinToString("  ·  ")
    if (meta.isNotEmpty()) {
        val m = Ui.texto(this, meta, 12f, T.texto3); m.setPadding(0, Ui.dp(this, 3), 0, 0); t.addView(m)
    }
    val nums = listOfNotNull(
        if (it.downloads > 0) "${fmtMil(it.downloads)} downloads" else null,
        if (it.curtidas > 0) "${it.curtidas} ♥" else null
    ).joinToString("  ·  ")
    if (nums.isNotEmpty()) { val n = Ui.texto(this, nums, 11.5f, T.texto3); n.setPadding(0, Ui.dp(this, 2), 0, 0); t.addView(n) }
    if (it.descricao.isNotEmpty()) {
        val d = Ui.texto(this, it.descricao, 13f, T.texto2)
        d.maxLines = 2; d.ellipsize = TextUtils.TruncateAt.END; d.setPadding(0, Ui.dp(this, 6), 0, 0); t.addView(d)
    }
    val dica = Ui.texto(this, if (it.partes.size > 1) "${it.partes.size} partes · toque para baixar" else "Toque para ver e baixar", 12f, T.verde, Ui.medio)
    dica.setPadding(0, Ui.dp(this, 7), 0, 0); t.addView(dica)
    linha.addView(t, Ui.peso())
    card.addView(linha)

    val alvo = it
    card.isClickable = true
    card.setOnClickListener { abrirTela { telaBibliotecaDetalhe(alvo) } }
    return card
}

fun MainActivity.telaBibliotecaDetalhe(it: Biblioteca.Item) {
    Relatorio.evento("biblioteca-item")
    val meta = listOf(it.cats.joinToString(", "), it.tamanho, if (it.versao.isNotEmpty()) "v" + it.versao else "")
        .filter { s -> s.isNotEmpty() }.joinToString("  ·  ")
    val col = coluna()
    col.addView(barraTopo(it.titulo, meta))

    if (it.capa.isNotEmpty()) {
        val iv = ImageView(this)
        iv.adjustViewBounds = true
        iv.maxWidth = Ui.dp(this, 260)
        iv.scaleType = ImageView.ScaleType.FIT_START
        iv.clipToOutline = true
        iv.background = Ui.forma(this, 0xFF121C30.toInt(), 16, 0)
        Biblioteca.capa(iv, this, it.capa)
        col.addView(iv, Ui.linhaLp(this, 0, 14))
    } else {
        col.addView(Biblioteca.capaBox(this, it, 180, 240), Ui.linhaLp(this, 0, 14))
    }

    // curtir + compartilhar
    val acoes = Ui.horizontal(this)
    val curtido = Biblioteca.curtiu(it.id)
    val bCurtir = Ui.botao(this, (if (curtido) "♥ Curtido" else "♡ Curtir") + if (it.curtidas > 0) " (${it.curtidas})" else "", if (curtido) T.verde else T.texto2, false) {
        val novo = !Biblioteca.curtiu(it.id)
        Biblioteca.marcarCurtiu(it.id, novo); it.curtidas = (it.curtidas + if (novo) 1 else -1).coerceAtLeast(0); Biblioteca.registrarCurtir(it.id, novo)
        abrirTelaAtual { telaBibliotecaDetalhe(it) }
    }
    acoes.addView(bCurtir, Ui.peso()); acoes.addView(Ui.espaco(this, 10, 1))
    acoes.addView(Ui.botao(this, "Compartilhar", T.texto2, false) {
        try {
            val txt = "Baixei \"${it.titulo}\" no SerpyraToolkit 🎮 Pega o app grátis: https://serpyratoolkit.pages.dev"
            startActivity(Intent.createChooser(Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, txt), "Compartilhar").addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
        } catch (e: Exception) { }
    }, Ui.peso())
    col.addView(acoes, Ui.linhaLp(this, 0, 14))

    if (it.descricao.isNotEmpty()) {
        val d = Ui.texto(this, it.descricao, 14f, T.texto2); d.setPadding(0, 0, 0, Ui.dp(this, 14)); col.addView(d)
    }

    if (it.partes.isEmpty()) {
        col.addView(Ui.texto(this, "Este item ainda não tem link de download.", 14f, T.texto3))
    } else {
        if (it.partes.size > 1) {
            val av = Ui.texto(this, "Este jogo vem em ${it.partes.size} partes. Baixe todas e junte conforme a descrição.", 12.5f, T.texto3)
            av.setPadding(0, 0, 0, Ui.dp(this, 10)); col.addView(av)
        }
        for ((idx, p) in it.partes.withIndex()) {
            val rotulo = if (p.nome.isNotEmpty()) "Baixar · ${p.nome}" else if (it.partes.size > 1) "Baixar parte ${idx + 1}" else "Baixar"
            col.addView(Ui.botao(this, rotulo, T.verde, idx == 0) {
                Biblioteca.marcarBaixou(it.id); Biblioteca.registrarBaixou(it.id); baixarBiblioteca(p.url)
            }, Ui.linhaLp(this, 0, 10))
        }
        val idRep = it.id
        val rep = Ui.texto(this, "Link não funciona? Avise a gente", 12.5f, T.texto3, Ui.medio)
        rep.setPadding(0, Ui.dp(this, 10), 0, 0); rep.isClickable = true
        rep.setOnClickListener {
            Biblioteca.reportar(idRep, ""); android.widget.Toast.makeText(this, "Obrigado! Avisamos o dono.", android.widget.Toast.LENGTH_SHORT).show()
        }
        col.addView(rep)
    }
    setContentView(raiz(col))
}

private fun fmtMil(n: Int): String = if (n >= 1000) (String.format(java.util.Locale.US, "%.1f", n / 1000.0).removeSuffix(".0")) + " mil" else n.toString()

private fun MainActivity.baixarBiblioteca(url: String) {
    try {
        startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(url)))
    } catch (e: Exception) {
        try {
            val cb = getSystemService(Context.CLIPBOARD_SERVICE) as android.content.ClipboardManager
            cb.setPrimaryClip(android.content.ClipData.newPlainText("Link para baixar", url))
        } catch (e2: Exception) { }
    }
}
