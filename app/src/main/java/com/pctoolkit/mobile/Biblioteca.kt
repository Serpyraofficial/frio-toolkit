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
        val partes: List<Parte>, val capa: String, val atualizadoEm: String
    )

    @Volatile var itens: List<Item>? = null
    @Volatile var categorias: List<String> = emptyList()
    @Volatile var erro: String = ""
    var filtro: String = ""   // "" = Tudo; "__outros__" = sem categoria; senão o nome
    var busca: String = ""
    private val memoria = HashMap<String, Bitmap>()

    fun carregar(onPronto: () -> Unit) {
        Thread {
            try {
                val (code, txt) = Servidor.http("GET", "/biblioteca", null)
                if (code == 200) {
                    val raiz = JSONObject(txt)
                    val cats = ArrayList<String>()
                    raiz.optJSONArray("categorias")?.let { for (k in 0 until it.length()) it.optString(k).takeIf { s -> s.isNotEmpty() }?.let { s -> cats.add(s) } }
                    categorias = cats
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
                                link, partes, o.optString("capa"), o.optString("atualizadoEm")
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

    // filtros por categoria
    val comItens = Biblioteca.categorias.filter { c -> lista.any { it.cats.contains(c) } }
    val temOutros = lista.any { item -> item.cats.isEmpty() || item.cats.none { it in Biblioteca.categorias } }
    if (comItens.isNotEmpty()) {
        val fila = Ui.horizontal(this); fila.gravity = Gravity.CENTER_VERTICAL
        fila.addView(chipFiltro("Tudo", "", Biblioteca.filtro == ""))
        for (c in comItens) { fila.addView(Ui.espaco(this, 8, 1)); fila.addView(chipFiltro(c, c, Biblioteca.filtro == c)) }
        if (temOutros) { fila.addView(Ui.espaco(this, 8, 1)); fila.addView(chipFiltro("Outros", "__outros__", Biblioteca.filtro == "__outros__")) }
        val sc = android.widget.HorizontalScrollView(this); sc.isHorizontalScrollBarEnabled = false; sc.addView(fila)
        col.addView(sc, Ui.linhaLp(this, 0, 12))
    }

    val listaBox = Ui.vertical(this)
    col.addView(listaBox)
    fun pintar() {
        listaBox.removeAllViews()
        val q = Biblioteca.busca.trim().lowercase()
        val porCat = when {
            Biblioteca.filtro.isEmpty() -> lista
            Biblioteca.filtro == "__outros__" -> lista.filter { item -> item.cats.isEmpty() || item.cats.none { it in Biblioteca.categorias } }
            else -> lista.filter { it.cats.contains(Biblioteca.filtro) }
        }
        val mostrados = if (q.isEmpty()) porCat else porCat.filter {
            it.titulo.lowercase().contains(q) || it.descricao.lowercase().contains(q) || it.cats.any { c -> c.lowercase().contains(q) }
        }
        if (mostrados.isEmpty()) listaBox.addView(Ui.texto(this, if (q.isEmpty()) "Nada nesta categoria ainda." else "Nenhum jogo com esse nome.", 14f, T.texto3), Ui.linhaLp(this, 4, 0))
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

    val iv = ImageView(this)
    iv.scaleType = ImageView.ScaleType.CENTER_CROP
    iv.background = Ui.forma(this, 0xFF121C30.toInt(), 12, 0)
    iv.clipToOutline = true
    val lpImg = LinearLayout.LayoutParams(Ui.dp(this, 88), Ui.dp(this, 118)); lpImg.rightMargin = Ui.dp(this, 12)
    iv.layoutParams = lpImg
    Biblioteca.capa(iv, this, it.capa)
    linha.addView(iv)

    val t = Ui.vertical(this)
    val tituloL = Ui.horizontal(this)
    tituloL.addView(Ui.texto(this, it.titulo, 16.5f, T.texto, Ui.negrito), Ui.peso())
    val est = Biblioteca.estado(it)
    if (est != 0) tituloL.addView(Ui.chip(this, if (est == 1) "NOVO" else "ATUALIZADO", if (est == 1) T.verde else T.azul))
    t.addView(tituloL)

    val meta = listOf(it.cats.joinToString(", "), it.tamanho, if (it.versao.isNotEmpty()) "v" + it.versao else "")
        .filter { s -> s.isNotEmpty() }.joinToString("  ·  ")
    if (meta.isNotEmpty()) {
        val m = Ui.texto(this, meta, 12f, T.texto3); m.setPadding(0, Ui.dp(this, 3), 0, 0); t.addView(m)
    }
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
    }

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
            col.addView(Ui.botao(this, rotulo, T.verde, idx == 0) { baixarBiblioteca(p.url) }, Ui.linhaLp(this, 0, 10))
        }
    }
    setContentView(raiz(col))
}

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
