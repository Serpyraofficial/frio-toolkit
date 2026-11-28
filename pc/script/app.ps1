# ======================================================================
# SerpyraToolkit para PC - ponte entre a janela e o PC-Toolkit.
# A janela roda:  powershell -File app.ps1 -Acao <id>
# Cores, perguntas e limpeza de tela viram marcas que a janela entende:
#   ESC[c:Cor] texto ESC[c:]       -> texto colorido
#   ESC[2J                          -> limpar a tela
#   ESC[p] pergunta ESC[/p]         -> a janela mostra a pergunta e o campo de resposta
# Arquivo ASCII de proposito (Windows PowerShell 5.1).
# ======================================================================
param([string]$Acao = '')
# argumento extra (nome do jogo, itens a corrigir...) vem por variavel de ambiente para nao ter problema com aspas
$script:Arg = [string]$env:SERPYRA_ARG
$script:Arg2 = [string]$env:SERPYRA_ARG2

$ErrorActionPreference = 'SilentlyContinue'
$ProgressPreference = 'SilentlyContinue'
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }
try { [Console]::InputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }

$script:ESC = [char]27
$script:TeclaArq = Join-Path $env:TEMP 'serpyra-pc-tecla.txt'
Remove-Item $script:TeclaArq -Force -ErrorAction SilentlyContinue

# o PC-Toolkit (preparado: sem o menu de texto)
. (Join-Path $PSScriptRoot 'toolkit.ps1')

# ---------- saida para a janela ----------
function Write-Host {
    param(
        [Parameter(Position = 0, ValueFromRemainingArguments = $true)] $Object,
        $ForegroundColor, $BackgroundColor,
        [switch] $NoNewline,
        $Separator = ' '
    )
    $t = ''
    if ($null -ne $Object) { $t = (@($Object) | ForEach-Object { [string]$_ }) -join [string]$Separator }
    if ($null -ne $ForegroundColor -and [string]$ForegroundColor -ne '') {
        $t = $script:ESC + '[c:' + [string]$ForegroundColor + ']' + $t + $script:ESC + '[c:]'
    }
    if ($NoNewline) { [Console]::Out.Write($t) } else { [Console]::Out.Write($t + "`n") }
    [Console]::Out.Flush()
}

function Clear-Host {
    [Console]::Out.Write($script:ESC + '[2J')
    [Console]::Out.Flush()
}

function Read-Host {
    param([Parameter(Position = 0)] $Prompt, [switch] $AsSecureString)
    [Console]::Out.Write($script:ESC + '[p]' + [string]$Prompt + $script:ESC + '[/p]')
    [Console]::Out.Flush()
    $l = [Console]::In.ReadLine()
    if ($null -eq $l) { $l = '' }
    [Console]::Out.Write([string]$l + "`n"); [Console]::Out.Flush()
    if ($AsSecureString) { return (ConvertTo-SecureString $l -AsPlainText -Force) }
    return $l
}

# teclas: a janela grava a letra num arquivo (botoes Parar, Manter, Desfazer)
function Tecla-Disponivel { return (Test-Path $script:TeclaArq) }
function Ler-Tecla {
    $t = ''
    try { $t = [string](Get-Content $script:TeclaArq -Raw -ErrorAction Stop) } catch { }
    Remove-Item $script:TeclaArq -Force -ErrorAction SilentlyContinue
    $t = $t.Trim().ToUpper()
    if ($t.Length -gt 1) { $t = $t.Substring(0, 1) }
    return [pscustomobject]@{ Key = $t; KeyChar = $t }
}

# dados para as telas da janela (ESC[json] ... ESC[/json])
function Saida-Json($o) {
    $j = ConvertTo-Json -InputObject $o -Depth 6 -Compress
    [Console]::Out.Write($script:ESC + '[json]' + $j + $script:ESC + '[/json]' + "`n")
    [Console]::Out.Flush()
}

function RaioX-Json {
    $lista = @(Get-ChecagensFps)
    $total = 0; $ok = 0
    foreach ($c in $lista) { if ($c.Estado -ne 'INFO') { $total += $c.Peso; if ($c.Estado -eq 'OK') { $ok += $c.Peso } } }
    $nota = 100
    if ($total -gt 0) { $nota = [int][math]::Round(($ok / $total) * 100, 0) }
    $cfg = Load-Config
    $antes = 0; if ($cfg.UltimaNotaFps) { $antes = [int]$cfg.UltimaNotaFps }
    $cfg | Add-Member -NotePropertyName UltimaNotaFps -NotePropertyValue $nota -Force
    Save-Config $cfg
    Write-Log ("Raio-X FPS (janela): nota {0}" -f $nota)
    $itens = @($lista | ForEach-Object { [pscustomobject]@{ Grupo = [string]$_.Grupo; Nome = [string]$_.Nome; Estado = [string]$_.Estado; Detalhe = [string]$_.Detalhe; Corrige = [bool]$_.Fix; Auto = [bool]$_.Auto; Peso = [int]$_.Peso } })
    Saida-Json ([pscustomobject]@{ nota = $nota; antes = $antes; itens = $itens })
}

function RaioX-Corrigir {
    $nomes = @($script:Arg -split '\|' | Where-Object { $_ })
    $lista = @(Get-ChecagensFps)
    $alvos = @($lista | Where-Object { $_.Fix -and ($nomes -contains [string]$_.Nome) })
    if ($alvos.Count -eq 0) { Show-Aviso 'Nada para corrigir.'; return }
    if ($script:Arg2 -eq 'ponto') { Criar-PontoRestauracao 'SerpyraToolkit - antes do Raio-X de FPS' }
    foreach ($c in $alvos) {
        Write-Host ''
        Write-Host ('--> ' + $c.Nome) -ForegroundColor Cyan
        try { & $c.Fix $c.Arg } catch { Show-Aviso ('Falhou: ' + $_.Exception.Message) }
    }
    Write-Host ''
    Show-Ok 'Correcoes aplicadas. Reinicie o PC e rode o Raio-X de novo para ver a nota nova.'
}

function Jogos-Json {
    $l = @(Get-JogosInstalados | ForEach-Object { [pscustomobject]@{ Nome = [string]$_.Nome; Origem = [string]$_.Origem; Pasta = [string]$_.Pasta } })
    Saida-Json ([pscustomobject]@{ jogos = $l })
}

function Temp-Fluxo {
    while ($true) {
        $t = Get-Termica
        $g = Get-GpuNvidia
        $top = @(Get-TopCpu 4)
        $mem = $null
        try { $os = Get-CimInstance Win32_OperatingSystem; $mem = [pscustomobject]@{ Livre = [math]::Round($os.FreePhysicalMemory / 1MB, 1); Total = [math]::Round($os.TotalVisibleMemorySize / 1MB, 1) } } catch { }
        Saida-Json ([pscustomobject]@{ cpu = $t; gpu = $g; top = $top; mem = $mem; em = (Get-Date).ToString('HH:mm:ss') })
        Start-Sleep -Seconds 2
    }
}

function Rede-Json {
    $alvos = @(@{ n = 'Cloudflare'; h = '1.1.1.1' }, @{ n = 'Google'; h = '8.8.8.8' }, @{ n = 'Quad9'; h = '9.9.9.9' })
    $out = @()
    foreach ($a in $alvos) {
        $r = Medir-Ping $a.h 10
        $out += [pscustomobject]@{ Nome = $a.n; Host = $a.h; Media = $(if ($r) { $r.Media } else { -1 }); Jitter = $(if ($r) { $r.Jitter } else { -1 }); Perda = $(if ($r) { $r.Perda } else { 100 }) }
    }
    $dns = @()
    try { $dns = @(Get-DnsClientServerAddress -AddressFamily IPv4 -ErrorAction Stop | Where-Object { $_.ServerAddresses } | Select-Object -First 1 -ExpandProperty ServerAddresses) } catch { }
    Saida-Json ([pscustomobject]@{ alvos = $out; dns = $dns })
}

function Resumo-Json {
    $d = Get-PSDrive C
    $os = Get-CimInstance Win32_OperatingSystem
    $cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
    $gpu = @(Get-CimInstance Win32_VideoController | Select-Object -ExpandProperty Name) -join ' + '
    $cfg = Load-Config
    Saida-Json ([pscustomobject]@{ discoLivre = [math]::Round($d.Free / 1GB, 1); discoTotal = [math]::Round(($d.Used + $d.Free) / 1GB, 0); memLivre = [math]::Round($os.FreePhysicalMemory / 1MB, 1); memTotal = [math]::Round($os.TotalVisibleMemorySize / 1MB, 0); cpu = [string]$cpu.Name; gpu = $gpu; windows = [string]$os.Caption; nota = [int]$cfg.UltimaNotaFps })
}


# ======================================================================
# 2.1: telas proprias (limpeza, inicializacao, seguranca, quarentena)
# ======================================================================
function Tamanho-Caminho($c) {
    if (-not (Test-Path -Path $c -ErrorAction SilentlyContinue)) { return [int64]0 }
    $t = [int64]0
    foreach ($i in @(Get-ChildItem -Path $c -Force -ErrorAction SilentlyContinue)) {
        if ($i.PSIsContainer) { $t += (Get-FolderSize $i.FullName) } else { $t += $i.Length }
    }
    return $t
}

function Tamanho-Lixeira {
    $t = [int64]0
    try {
        $sh = New-Object -ComObject Shell.Application
        foreach ($it in @($sh.Namespace(10).Items())) { try { $t += [int64]$it.ExtendedProperty('Size') } catch { } }
    } catch { }
    return $t
}

function Limpeza-Json {
    $padrao = @(Get-AlvosLimpeza $false | ForEach-Object { $_.Nome })
    $itens = @()
    foreach ($a in @(Get-AlvosLimpeza $true)) {
        $b = [int64]0
        foreach ($c in $a.Paths) { $b += (Tamanho-Caminho $c) }
        $aberto = $false
        if ($a.Procs.Count -gt 0 -and (Get-Process -Name $a.Procs -ErrorAction SilentlyContinue)) { $aberto = $true }
        $itens += [pscustomobject]@{ Nome = [string]$a.Nome; Bytes = $b; Profundo = -not ($padrao -contains $a.Nome); Aberto = $aberto }
    }
    $itens += [pscustomobject]@{ Nome = 'Lixeira'; Bytes = (Tamanho-Lixeira); Profundo = $false; Aberto = $false }
    $itens += [pscustomobject]@{ Nome = 'Downloads do Windows Update'; Bytes = (Tamanho-Caminho "$env:SystemRoot\SoftwareDistribution\Download"); Profundo = $false; Aberto = $false }
    $d = Get-PSDrive C
    Saida-Json ([pscustomobject]@{ livre = [int64]$d.Free; total = [int64]($d.Used + $d.Free); itens = $itens })
}

function Limpeza-Fazer {
    param([switch]$Silencioso)
    $nomes = @($script:Arg -split '\|' | Where-Object { $_ })
    $fechar = ($script:Arg2 -eq 'fechar')
    $script:Simular = $false
    $script:TotalLimpo = [int64]0
    $script:LocaisLimpos = 0
    $antes = (Get-PSDrive C).Free
    Write-Host 'Limpando o que voce marcou...' -ForegroundColor Cyan
    foreach ($a in @(Get-AlvosLimpeza $true)) {
        if ($nomes -notcontains $a.Nome) { continue }
        if ($a.Procs.Count -gt 0) {
            $ab = @(Get-Process -Name $a.Procs -ErrorAction SilentlyContinue)
            if ($ab.Count -gt 0 -and $fechar) { $ab | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep -Seconds 2 }
            if (Get-Process -Name $a.Procs -ErrorAction SilentlyContinue) { Show-Aviso ('{0} esta aberto. Pulei.' -f $a.Nome); continue }
        }
        foreach ($c in $a.Paths) { [void](Limpar-Pasta (Get-Rotulo $a.Nome $c) $c) }
    }
    if ($nomes -contains 'Downloads do Windows Update') {
        $svc = @()
        foreach ($s in 'wuauserv', 'bits') { $sv = Get-Service -Name $s -ErrorAction SilentlyContinue; if ($sv -and $sv.Status -eq 'Running') { $svc += $s } }
        if ($svc.Count -gt 0) { Stop-Service -Name $svc -Force -ErrorAction SilentlyContinue }
        [void](Limpar-Pasta 'Downloads do Windows Update' "$env:SystemRoot\SoftwareDistribution\Download")
        if ($svc.Count -gt 0) { Start-Service -Name $svc -ErrorAction SilentlyContinue }
    }
    if ($nomes -contains 'Lixeira') { Clear-RecycleBin -Force -ErrorAction SilentlyContinue; Show-Ok 'Lixeira esvaziada' }
    & ipconfig.exe /flushdns | Out-Null
    $ganho = [int64]((Get-PSDrive C).Free - $antes)
    if ($ganho -lt $script:TotalLimpo) { $ganho = $script:TotalLimpo }
    Write-Host ''
    Show-Ok ('Pronto! Liberado: ' + (Format-Size $ganho))
    Write-Log ('Limpeza (janela): ' + (Format-Size $ganho))
    Saida-Json ([pscustomobject]@{ liberado = $ganho; texto = (Format-Size $ganho) })
}

# limpeza semanal: so o que e seguro e nao precisa fechar nada
function Limpeza-Auto {
    $alvos = @(Get-AlvosLimpeza $false | ForEach-Object { $_.Nome })
    $script:Arg = (($alvos + 'Downloads do Windows Update') -join '|')
    $script:Arg2 = ''
    Limpeza-Fazer
}

function Inicio-Json {
    $script:SigCache = @{}
    $l = @()
    foreach ($i in @(Get-ItensInicializacao)) {
        $exe = Get-ExeDoComando $i.Comando
        $sig = ''
        if ($exe -and (Test-Path -LiteralPath $exe)) { $sig = Get-Assinatura $exe }
        $editor = ''
        if ($sig -like 'Valida:*') { $editor = $sig.Substring(8) }
        $l += [pscustomobject]@{ Nome = [string]$i.Nome; Comando = [string]$i.Comando; Origem = [string]$i.Origem; Apr = [string]$i.Apr; Ativo = [bool](Test-InicialAtivo $i.Apr $i.Nome); Editor = $editor; Assinado = ($sig -like 'Valida:*') }
    }
    Saida-Json ([pscustomobject]@{ itens = $l })
}

function Inicio-Set {
    $p = $script:Arg -split '\|', 2
    $ligar = ($p[0] -eq '1')
    $apr = $p[1]
    Set-InicialAtivo $apr $script:Arg2 $ligar
    Write-Log ('Inicializacao (janela): ' + $script:Arg2 + ' = ' + $ligar)
    Saida-Json ([pscustomobject]@{ ok = $true; ativo = [bool](Test-InicialAtivo $apr $script:Arg2) })
}

function Arq-UltimoScan { return (Join-Path $env:ProgramData 'PC-Toolkit-Quarentena\ultimo-scan.xml') }

function Scan-Json {
    $modo = $script:Arg; if (-not $modo) { $modo = 'Rapida' }
    $script:Achados = New-Object System.Collections.ArrayList
    $script:ChavesAch = @{}
    $script:ProcMap = @{}
    $script:SigCache = @{}
    Scan-Processos; Scan-Consumo; Scan-GpuUso; Scan-Rede; Scan-Persistencia
    Scan-Configuracao; Scan-Contas
    if ($modo -eq 'Completa') { Scan-Eventos; Scan-Arquivos -SoMineradores $false }
    $lista = @($script:Achados | Sort-Object -Property @{ Expression = 'Sev'; Descending = $true }, Cat)
    try {
        $pasta = Split-Path (Arq-UltimoScan) -Parent
        if (-not (Test-Path $pasta)) { New-Item -ItemType Directory -Path $pasta -Force | Out-Null }
        Export-Clixml -InputObject $lista -LiteralPath (Arq-UltimoScan) -Depth 5
    } catch { }
    Salvar-Relatorio $lista $modo
    Write-Log ('Varredura (janela) ' + $modo + ': ' + $lista.Count + ' achados')
    $n = 0
    $saida = @($lista | ForEach-Object { $n++; [pscustomobject]@{ I = $n; Sev = [int]$_.Sev; Cat = [string]$_.Cat; Titulo = [string]$_.Titulo; Detalhe = [string]$_.Detalhe; TemAcao = [bool]$_.Acao } })
    Saida-Json ([pscustomobject]@{ modo = $modo; achados = $saida; data = (Get-Date).ToString('dd/MM HH:mm') })
}

function Scan-Tratar {
    $lista = @()
    try { $lista = @(Import-Clixml -LiteralPath (Arq-UltimoScan)) } catch { }
    if ($lista.Count -eq 0) { Show-Aviso 'Faca a varredura de novo: nao achei o resultado anterior.'; return }
    $ids = @($script:Arg -split '\|' | Where-Object { $_ } | ForEach-Object { [int]$_ })
    if ($script:Arg2 -eq 'ponto') { Criar-PontoRestauracao 'SerpyraToolkit - antes de tratar ameacas' }
    foreach ($ix in $ids) {
        if ($ix -lt 1 -or $ix -gt $lista.Count) { continue }
        $a = $lista[$ix - 1]
        if ($a.Acao -is [System.Management.Automation.PSObject]) { $h = @{}; foreach ($pp in $a.Acao.PSObject.Properties) { $h[$pp.Name] = $pp.Value }; $a.Acao = $h }
        Write-Host ''
        Write-Host ('--- [{0}] {1}' -f (Get-SevNome $a.Sev), $a.Titulo) -ForegroundColor (Get-SevCor $a.Sev)
        Tratar-Achado $a
    }
    Write-Host ''
    Show-Ok 'Pronto. Rode a varredura de novo depois de reiniciar para confirmar que nada voltou.'
}

function Quar-Json {
    $l = @(Load-QuarIndex | ForEach-Object { [pscustomobject]@{ Id = [string]$_.Id; Tipo = [string]$_.Tipo; Original = [string]$_.Original; Data = [string]$_.Data; Motivo = [string]$_.Motivo } })
    Saida-Json ([pscustomobject]@{ itens = $l })
}

function Quar-Restaurar {
    $ids = @($script:Arg -split '\|' | Where-Object { $_ })
    $idx = @(Load-QuarIndex)
    foreach ($i in @($idx | Where-Object { $ids -contains [string]$_.Id })) {
        try {
            if ($i.Tipo -eq 'Arquivo') {
                $q = Join-Path $script:QuarDir ($i.Id + '.quar')
                if (Test-Path -LiteralPath $q) {
                    $pasta = Split-Path -Parent $i.Original
                    if (-not (Test-Path -LiteralPath $pasta)) { New-Item -ItemType Directory -Path $pasta -Force | Out-Null }
                    Move-Item -LiteralPath $q -Destination $i.Original -Force
                }
            } elseif ($i.Tipo -eq 'Registro') {
                if (-not (Test-Path -LiteralPath $i.Path)) { New-Item -Path $i.Path -Force | Out-Null }
                Set-ItemProperty -LiteralPath $i.Path -Name $i.Name -Value $i.Valor -Type String -Force
            }
            $idx = @($idx | Where-Object { $_.Id -ne $i.Id })
        } catch { }
    }
    Save-QuarIndex $idx
    Quar-Json
}

function Quar-Esvaziar {
    Get-ChildItem -LiteralPath $script:QuarDir -Filter '*.quar' -Force -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
    Save-QuarIndex @()
    Quar-Json
}

# ======================================================================
# 2.1: Modo Jogo automatico (sem perguntas). Arg = pasta do jogo, Arg2 = nome
# ======================================================================
function Turbo-Auto {
    $cfg = Load-Config
    $perfil = 'Maximo'; if ($cfg.PerfilJogo) { $perfil = [string]$cfg.PerfilJogo }
    if (@('Maximo', 'Frio', 'Silencioso', 'Manter') -notcontains $perfil) { $perfil = 'Maximo' }
    $maxPct = 100; if ($perfil -eq 'Frio') { $maxPct = 99 } elseif ($perfil -eq 'Silencioso') { $maxPct = 70 }
    $sel = [pscustomobject]@{ Nome = $script:Arg2; Pasta = $script:Arg; JaAberto = $true; Exe = $null; ProcBase = $null }
    $esquemaAntes = $null; $esquemaTemp = $null; $parados = @(); $prioOrig = @{}; $timerAtivo = $false
    $inicio = Get-Date; $pico = 0; $pmProc = $null; $pmCsv = $null
    $amGpu = New-Object System.Collections.ArrayList; $amCore = New-Object System.Collections.ArrayList
    try {
        $parados = @(Pausar-Servicos)
        if ($perfil -ne 'Manter') {
            $esquemaAntes = Get-EsquemaAtivo
            $esquemaTemp = New-EsquemaPerfil $perfil $maxPct
            if ($esquemaTemp) { & powercfg.exe /setactive $esquemaTemp 2>&1 | Out-Null }
        }
        Save-Sessao $esquemaAntes $esquemaTemp $parados
        Initialize-Fps | Out-Null
        if (Set-TimerResolucao $true) { $timerAtivo = $true }
        [void](Limpar-Standby)
        $procs = @(Get-ProcessosJogo $sel $null)
        foreach ($p in $procs) { try { $p.PriorityClass = 'High' } catch { } }
        $prioOrig = Rebaixar-SegundoPlano @($procs | ForEach-Object { $_.Id })
        Saida-Json ([pscustomobject]@{ evento = 'ligado'; jogo = $sel.Nome; perfil = $perfil; fundo = $prioOrig.Count })
        $pm = Get-PresentMonPath
        $ajust = @{}; foreach ($p in $procs) { $ajust[$p.Id] = $true }
        $sem = $null; $ultimaPurga = Get-Date; $ultimaT = [datetime]::MinValue
        while ($true) {
            $procs = @(Get-ProcessosJogo $sel $null)
            if ($procs.Count -eq 0) {
                if (-not $sem) { $sem = Get-Date }
                if (((Get-Date) - $sem).TotalSeconds -gt 20) { break }
            } else {
                $sem = $null
                foreach ($p in $procs) { if (-not $ajust.ContainsKey($p.Id)) { $ajust[$p.Id] = $true; try { $p.PriorityClass = 'High' } catch { } } }
                $principal = $procs | Sort-Object WorkingSet64 -Descending | Select-Object -First 1
                if ($pm -and -not $pmProc -and $principal -and ((Get-Date) - $inicio).TotalSeconds -ge 25) {
                    $pmCsv = Join-Path $env:TEMP ('pctk-auto-' + (Get-Date -Format 'yyyyMMddHHmmss') + '.csv')
                    $pmProc = Iniciar-PresentMon $pm ($principal.ProcessName + '.exe') $pmCsv 0 (@(Get-EstilosPresentMon $pm)[0])
                }
                if (((Get-Date) - $ultimaT).TotalSeconds -ge 20) {
                    $ultimaT = Get-Date
                    $t = Get-Termica
                    if ($null -ne $t.TempC -and $t.TempC -gt $pico) { $pico = $t.TempC }
                    $ga = Get-AmostraGpu $principal.Id; $nmx = Get-NucleoMax
                    if ($null -ne $ga.Uso3D) { [void]$amGpu.Add($ga.Uso3D) }
                    if ($null -ne $nmx) { [void]$amCore.Add($nmx) }
                }
                if (((Get-Date) - $ultimaPurga).TotalSeconds -ge 60) {
                    $ultimaPurga = Get-Date
                    $osM = Get-CimInstance Win32_OperatingSystem
                    if ($osM -and ([double]$osM.FreePhysicalMemory / 1024) -lt [math]::Max(1024, ([double]$osM.TotalVisibleMemorySize / 1024) * 0.10)) { [void](Limpar-Standby) }
                }
            }
            Start-Sleep -Seconds 5
        }
        $fpsRes = $null
        if ($pmProc) { Parar-PresentMon $pmProc; $pmProc = $null; Start-Sleep -Seconds 1; if ($pmCsv -and (Test-Path -LiteralPath $pmCsv)) { $fpsRes = Ler-CsvPresentMon $pmCsv; Remove-Item -LiteralPath $pmCsv -Force -ErrorAction SilentlyContinue } }
        $garg = Get-Gargalo $amGpu $amCore $fpsRes
        $dur = (Get-Date) - $inicio
        $hs = [pscustomobject]@{ Data = (Get-Date -Format 'yyyy-MM-dd HH:mm'); Jogo = [string]$sel.Nome; Min = [int][math]::Round($dur.TotalMinutes, 0); Perfil = $perfil; PicoCpu = [int]$pico; Fps = $null; Low1 = $null; Gargalo = $garg; Turbo = $true; Auto = $true }
        if ($fpsRes) { $hs.Fps = $fpsRes.Fps; $hs.Low1 = $fpsRes.Low1 }
        Registrar-SessaoHistorico $hs
        Write-Log ('Modo Jogo automatico: ' + $sel.Nome + ' ' + $hs.Min + ' min')
        Saida-Json ([pscustomobject]@{ evento = 'fim'; jogo = $sel.Nome; min = $hs.Min; pico = $hs.PicoCpu; fps = $hs.Fps; low1 = $hs.Low1 })
    } finally {
        if ($pmProc) { Parar-PresentMon $pmProc }
        if ($timerAtivo) { [void](Set-TimerResolucao $false) }
        if ($prioOrig -and $prioOrig.Count -gt 0) { Restaurar-Prioridades $prioOrig }
        if ($esquemaTemp) {
            $volta = $esquemaAntes
            if (-not (Test-EsquemaExiste $volta)) { $volta = 'SCHEME_BALANCED' }
            & powercfg.exe /setactive $volta 2>&1 | Out-Null
            & powercfg.exe /delete $esquemaTemp 2>&1 | Out-Null
        }
        foreach ($sv in $parados) { Start-Service -Name $sv -ErrorAction SilentlyContinue }
        Remove-Item -LiteralPath $script:SessaoFile -Force -ErrorAction SilentlyContinue
    }
}

function Perfil-Set {
    $cfg = Load-Config
    $cfg | Add-Member -NotePropertyName PerfilJogo -NotePropertyValue $script:Arg -Force
    Save-Config $cfg
    Saida-Json ([pscustomobject]@{ ok = $true })
}

function Historico-Json {
    Saida-Json ([pscustomobject]@{ bench = @(Load-JsonLista $script:BenchFile | Select-Object -Last 60); sessoes = @(Load-JsonLista $script:HistFile | Select-Object -Last 60); perfil = [string](Load-Config).PerfilJogo })
}

function Otimizar-Auto {
    $lista = @(Get-ChecagensFps)
    $cfg = Load-Config
    $antes = [int]$cfg.UltimaNotaFps
    $alvos = @($lista | Where-Object { $_.Fix -and $_.Auto })
    $n = 0
    foreach ($c in $alvos) { try { & $c.Fix $c.Arg; $n++ } catch { } }
    $l2 = @(Get-ChecagensFps); $tot = 0; $ok = 0
    foreach ($c in $l2) { if ($c.Estado -ne 'INFO') { $tot += $c.Peso; if ($c.Estado -eq 'OK') { $ok += $c.Peso } } }
    $nota = 100; if ($tot -gt 0) { $nota = [int][math]::Round(($ok / $tot) * 100, 0) }
    $cfg | Add-Member -NotePropertyName UltimaNotaFps -NotePropertyValue $nota -Force; Save-Config $cfg
    Saida-Json ([pscustomobject]@{ corrigidos = $n; nota = $nota; antes = $antes })
}

# ---------- o que a janela pode pedir ----------
$acoes = @{
    'raiox'         = { RaioX-Fps }
    'modojogo'      = { Modo-Jogo }
    'bench'         = { Benchmark-Fps }
    'graficos'      = { Otimizar-Graficos }
    'tela'          = { Menu-Tela }
    'historico'     = { Mostrar-Historico }
    'rede'          = { Menu-Rede }
    'conexao'       = { Testar-ConexaoCompleta }
    'dns'           = { Testar-Dns }
    'latencia'      = { Otimizar-Latencia }
    'tweaks'        = { Aplicar-TweaksJogo }
    'ram'           = { Liberar-RAM @() }
    'centralfps'    = { Menu-FPS }
    'limpeza'       = { Menu-Limpeza }
    'limparapida'   = { Limpar-PC }
    'aparencia'     = { Otimizar-Inteligente }
    'temperatura'   = { Menu-Temperatura }
    'monitor'       = { Monitor-Temperatura }
    'inicializacao' = { Gerenciar-Inicializacao }
    'manutencao'    = { Menu-Manutencao }
    'megazord'      = { Menu-Megazord }
    'desfazer'      = { Desfazer }
    'assistente'    = { Assistente-Completo }
    'scan'          = { Cacar-Ameacas -Modo 'Rapida' }
    'scanfull'      = { Cacar-Ameacas -Modo 'Completa' }
    'blindagem'     = { Menu-Blindagem }
    'seguranca'     = { Menu-Seguranca }
    'quarentena'    = { Menu-Quarentena }
    'recuperar'     = { }
    'raiox-json'    = { RaioX-Json }
    'raiox-corrigir'= { RaioX-Corrigir }
    'jogos-json'    = { Jogos-Json }
    'modojogo-jogo' = { Modo-Jogo -Preselecionado $script:Arg }
    'temp-fluxo'    = { Temp-Fluxo }
    'rede-json'     = { Rede-Json }
    'resumo-json'   = { Resumo-Json }
    'limpeza-json'  = { Limpeza-Json }
    'limpeza-fazer' = { Limpeza-Fazer }
    'limpeza-auto'  = { Limpeza-Auto }
    'inicio-json'   = { Inicio-Json }
    'inicio-set'    = { Inicio-Set }
    'scan-json'     = { Scan-Json }
    'scan-tratar'   = { Scan-Tratar }
    'quar-json'     = { Quar-Json }
    'quar-restaurar'= { Quar-Restaurar }
    'quar-esvaziar' = { Quar-Esvaziar }
    'turbo-auto'    = { Turbo-Auto }
    'perfil-set'    = { Perfil-Set }
    'historico-json'= { Historico-Json }
    'otimizar-auto'  = { Otimizar-Auto }
}

if (-not (Test-Admin)) {
    Write-Host 'O SerpyraToolkit precisa ser aberto como Administrador para mexer no Windows.' -ForegroundColor Red
    exit 3
}

# se o PC desligou no meio de um Modo Jogo, desfaz o que ficou pendente
Recuperar-Sessao

if (-not $acoes.ContainsKey($Acao)) {
    Write-Host ('Acao desconhecida: ' + $Acao) -ForegroundColor Red
    exit 2
}

try {
    & $acoes[$Acao]
} catch {
    Write-Host ''
    Write-Host ('Algo deu errado: ' + $_.Exception.Message) -ForegroundColor Red
    [Console]::Error.WriteLine('ERRO|' + $Acao + '|' + $_.Exception.GetType().Name + '|' + $_.Exception.Message + '|' + $_.InvocationInfo.ScriptLineNumber)
    exit 1
}
exit 0
