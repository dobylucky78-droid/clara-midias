// Clara Mídias — tela. Conversa com o programa por mensagens: pedir(tipo, dados) → Promise.
'use strict';
const $ = s => document.querySelector(s);
const $$ = s => Array.from(document.querySelectorAll(s));
let seq = 0;
const esperando = new Map();
let EST = null;        // estado (conexões)
let YT = null;         // dados do YouTube (última coleta)
let ORD = { campo: 'publicado', asc: false };
let META = { fb: null, ig: null };   // dados do Facebook e do Instagram (última coleta)
let REDE = 'youtube';                // rede aberta no Painel
let MORD = { campo: 'publicado', asc: false };

function pedir(tipo, dados = {}) {
  return new Promise((ok, erro) => {
    const id = ++seq;
    esperando.set(id, { ok, erro });
    window.chrome.webview.postMessage(Object.assign({}, dados, { tipo, pid: id }));
  });
}
window.chrome.webview.addEventListener('message', ev => {
  const m = ev.data;
  if (m.tipo === 'resp') {
    const p = esperando.get(m.pid); if (!p) return;
    esperando.delete(m.pid);
    m.ok ? p.ok(m.dados) : p.erro(new Error(m.erro));
  } else if (m.tipo === 'fila') {
    if (typeof carregarFila === 'function') carregarFila();
  } else if (m.tipo === 'andamento') {
    $('#trabalhandoTxt').textContent = m.texto;
  }
});

// ------------------------------------------------------------ utilidades
function esc(s) { return String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c])); }
const nf = new Intl.NumberFormat('pt-BR');
function num(n) { return nf.format(Math.round(n || 0)); }
function curto(n) {
  n = n || 0;
  if (Math.abs(n) >= 1e6) return (n / 1e6).toLocaleString('pt-BR', { maximumFractionDigits: 1 }) + ' mi';
  if (Math.abs(n) >= 1e4) return (n / 1e3).toLocaleString('pt-BR', { maximumFractionDigits: 1 }) + ' mil';
  return num(n);
}
function pct(n) { return (n || 0).toLocaleString('pt-BR', { maximumFractionDigits: 0 }) + '%'; }
function dur(s) {
  s = Math.round(s || 0); const h = Math.floor(s / 3600), m = Math.floor(s % 3600 / 60), ss = s % 60;
  return h ? `${h}:${String(m).padStart(2, '0')}:${String(ss).padStart(2, '0')}` : `${m}:${String(ss).padStart(2, '0')}`;
}
const DIAS = ['domingo', 'segunda', 'terça', 'quarta', 'quinta', 'sexta', 'sábado'];
const DIAS3 = ['dom', 'seg', 'ter', 'qua', 'qui', 'sex', 'sáb'];
function data(d) { const x = new Date(d); return x.toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit', year: '2-digit' }) + ' ' + DIAS3[x.getDay()] + ' ' + x.toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' }); }
function haQuanto(d) {
  if (!d) return 'nunca';
  const min = Math.round((Date.now() - new Date(d)) / 60000);
  if (min < 1) return 'agora'; if (min < 60) return `há ${min} min`;
  const h = Math.round(min / 60); if (h < 48) return `há ${h} h`;
  return `há ${Math.round(h / 24)} dias`;
}
const NOME_TIPO = { live: 'Live', video: 'Vídeo', short: 'Short' };
const NOME_TIPOS = { live: 'Lives', video: 'Vídeos', short: 'Shorts' };
function mediana(a) { if (!a.length) return 0; const s = [...a].sort((x, y) => x - y), m = s.length >> 1; return s.length % 2 ? s[m] : (s[m - 1] + s[m]) / 2; }
function media(a) { return a.length ? a.reduce((x, y) => x + y, 0) / a.length : 0; }

let avisoT;
function aviso(t, ruim) {
  const a = $('#aviso'); a.textContent = t; a.classList.toggle('ruim', !!ruim); a.hidden = false;
  clearTimeout(avisoT); avisoT = setTimeout(() => a.hidden = true, ruim ? 9000 : 3500);
}
async function trabalhar(texto, f) {
  $('#trabalhandoTxt').textContent = texto; $('#trabalhando').hidden = false;
  try { return await f(); } finally { $('#trabalhando').hidden = true; }
}

// ------------------------------------------------------------ abas
function irPara(aba) {
  $$('.abas button').forEach(b => b.classList.toggle('sel', b.dataset.aba === aba));
  $$('section.aba').forEach(s => s.hidden = s.dataset.aba !== aba);
  if (aba === 'inteligencia') desenharInteligencia();
  if (aba === 'comentarios') desenharComentarios();
  if (aba === 'assistente' && typeof desenharAssistente === 'function') desenharAssistente();
  if (aba === 'fila' && typeof carregarFila === 'function') carregarFila();
  if (aba === 'lives' && typeof abrirLives === 'function') abrirLives(false);
  window.scrollTo(0, 0);
}
$$('.abas button').forEach(b => b.onclick = () => irPara(b.dataset.aba));
$$('[data-ir]').forEach(b => b.onclick = () => irPara(b.dataset.ir));
$$('[data-fechar]').forEach(b => b.onclick = () => b.closest('.modal').hidden = true);
$$('.modal').forEach(m => m.addEventListener('click', e => { if (e.target === m) m.hidden = true; }));
document.addEventListener('keydown', e => { if (e.key === 'Escape') $$('.modal').forEach(m => m.hidden = true); });
$('#btnSobre').onclick = () => { $('#sobreVersao').textContent = 'versão ' + (EST?.versao || ''); $('#sobre').hidden = false; };
$$('#sobre [data-link]').forEach(b => b.onclick = () => pedir('abrir', { url: b.dataset.link }).catch(() => { }));

// ------------------------------------------------------------ início
async function comecar() {
  try {
    EST = await pedir('estado');
    $('#splashVersao').textContent = 'Versão ' + EST.versao;
    $('#faixaDemo').hidden = !EST.demo;
    YT = await pedir('dados');
    META = await pedir('dadosMeta');
    STORIES = await pedir('stories').catch(() => []);
    AGENDA = await pedir('agenda').catch(() => null);
    PREFS = Object.assign({ metas: {}, vistos: [], notificados: [] }, await pedir('prefs').catch(() => ({})));
    COMENT = await pedir('comentarios').catch(() => COMENT);
    await lerMarcos();
    desenharTudo();
  } catch (e) { aviso(e.message, true); }
  // (1.0.1) a abertura fica pelo menos 5 s na tela (pedido de 22/12), mesmo quando os dados chegam antes
  const falta = 5000 - performance.now();
  if (falta > 0) await new Promise(r => setTimeout(r, falta));
  $('#splash').classList.add('saindo'); setTimeout(() => $('#splash').hidden = true, 450);
  aplicarModo();
  if (!EST?.modo && !EST?.demo) $('#dlgModo').hidden = false;   // (1.0.0) 1ª vez: Master ou Cliente
  setInterval(mostrarQuando, 60e3);
  setTimeout(procurarVersaoNova, 15e3);   // versão nova no GitHub (só na cópia instalada e assinada)
  // (0.1.10) 📺 Lives: ao abrir (e a cada 2 h) já lê os roteiros novos do MiguelAngelus e deixa os textos prontos
  const lerRots = async () => { if (!EST?.agenda?.fonte) return; try { ROTS = await pedir('roteirosLer'); enviarProntas(); if (!$('section.aba[data-aba="lives"]').hidden) desenharLives(); } catch (e) { /* sem internet: fica o que já foi lido */ } };
  setTimeout(lerRots, 8e3); setInterval(lerRots, 2 * 3600e3);
  // (1.0.0) Cliente: os números vêm do Master pela nuvem (ao abrir e de meia em meia hora); nada de coleta aqui
  if (EST?.modo === 'cliente') {
    setTimeout(() => receber(true), 3e3); setInterval(() => receber(true), 30 * 60e3);
    return;
  }
  // coleta sozinha ao abrir (se a última tem mais de 6 horas) e a cada 6 horas com o programa aberto
  const velho = d => !d || Date.now() - new Date(d) > 6 * 3600e3;
  if ((EST?.yt?.conectado && velho(YT?.coletado)) || (EST?.meta?.conectado && velho(META?.fb?.coletado))) coletar(true);
  setInterval(() => coletar(true), 6 * 3600e3);
  if (EST?.meta?.conectado && !(META?.ig && velho(META.ig.coletado))) setTimeout(lerStories, 60e3);   // a coleta completa já lê os stories
  setInterval(lerStories, 3 * 3600e3);
  // acompanhamento dos posts recentes: 5 minutos depois de abrir e depois de hora em hora
  setTimeout(acompanhar, 5 * 60e3);
  setInterval(acompanhar, 3600e3);
}

// ------------------------------------------------------------ versão nova (GitHub), como na Clara Press
let ATUALIZACAO = null;
function mostrarVersaoNova(a) {
  ATUALIZACAO = a;
  $('#faixaAtualizarTexto').textContent = `Saiu o Clara Mídias ${a.nova} (você está na ${a.atual}).`;
  $('#faixaAtualizar').hidden = false;
}
async function procurarVersaoNova() {
  try { const a = await pedir('atualizacao'); if (a && a.nova && a.url) mostrarVersaoNova(a); }
  catch (e) { /* sem internet: tenta na próxima vez que abrir */ }
}
$('#btnBuscarVersao').onclick = async () => {
  try {
    const a = await trabalhar('Procurando versão nova…', () => pedir('atualizacao'));
    if (a && a.nova && a.url) { mostrarVersaoNova(a); $('#sobre').hidden = true; }
    else if (a && a.erro) aviso(a.erro, true);
    else if (a && a.ligada === false) aviso(`Esta cópia (${a.atual}) não é a instalada assinada: a atualização automática fica desligada.`);
    else aviso(`Você já está na versão mais nova (${a?.atual || EST?.versao || ''}).`);
  } catch (e) { aviso('Não deu para procurar agora (sem internet?): ' + e.message, true); }
};
$('#btnAtualizarDepois').onclick = () => { $('#faixaAtualizar').hidden = true; };
$('#btnAtualizar').onclick = async () => {
  if (!ATUALIZACAO) return;
  try { await trabalhar('Baixando a versão nova…', () => pedir('atualizar', { url: ATUALIZACAO.url })); }
  catch (e) { aviso('Não deu para atualizar: ' + e.message, true); }
};

// coleta todas as redes conectadas (YouTube, depois Facebook e Instagram)
async function coletar(sozinho) {
  const yt = EST?.yt?.conectado, mt = EST?.meta?.conectado, tt = EST?.tt?.conectado;
  if (!yt && !mt && !tt) { if (!sozinho) { aviso('Conecte uma rede primeiro (aba Conexões).', true); irPara('conexoes'); } return; }
  if ($('#btnColetar').disabled) return;
  $('#btnColetar').disabled = true;
  const erros = [];
  try {
    await trabalhar('Coletando…', async () => {
      if (yt) { try { YT = await pedir('ytColetar'); } catch (e) { erros.push('YouTube: ' + e.message); } }
      if (mt) { try { const r = await pedir('metaColetar'); META = { ...META, fb: r.fb, ig: r.ig }; erros.push(...(r.avisos || [])); } catch (e) { erros.push('Facebook/Instagram: ' + e.message); } }
      if (tt) { try { const r = await pedir('ttColetar'); META = { ...META, tt: r.tt }; } catch (e) { erros.push('TikTok: ' + e.message); } }
      if (EST?.agenda?.fonte) { try { AGENDA = await pedir('agendaLer'); MAPA_EV = null; } catch (e) { erros.push('Agenda: ' + e.message); } }
      try { COMENT = await pedir('comentariosLer'); } catch (e) { erros.push('Comentários: ' + e.message); }
    });
    EST = await pedir('estado').catch(() => EST);
    await lerMarcos();
    desenharTudo();
    if (erros.length) aviso(erros.join(' · '), true); else if (!sozinho) aviso('Números atualizados.');
  } finally { $('#btnColetar').disabled = false; }
  mandarPacote();
}

// ------------------------------------------------------------ (1.0.0) Master e Cliente
function aplicarModo() {
  const cli = EST?.modo === 'cliente';
  document.body.classList.toggle('cliente', cli);
  const sel = $('.abas button.sel');
  if (sel && getComputedStyle(sel).display === 'none') irPara('painel');
  desenharNuvem();
}
// Master: depois de cada coleta e acompanhamento, os números vão para a nuvem (para os Clientes)
async function mandarPacote() {
  if (EST?.modo !== 'master' || !EST?.nuvem?.fonte) return;
  try { EST = await pedir('pacoteEnviar'); desenharNuvem(); } catch (e) { /* tenta na próxima coleta */ }
}
// Cliente: busca o pacote do Master; se mudou, relê tudo
async function receber(sozinho) {
  if (EST?.modo !== 'cliente') return;
  if (!EST?.nuvem?.fonte) { if (!sozinho) { aviso('Entre primeiro com a conta Google da paróquia (aba ☁ Nuvem).', true); irPara('nuvem'); } desenharNuvem(); return; }
  try {
    const r = sozinho ? await pedir('pacoteReceber') : await trabalhar('Buscando os números do Master…', () => pedir('pacoteReceber'));
    EST = r.estado;
    if (r.mudou) {
      YT = await pedir('dados'); META = await pedir('dadosMeta'); STORIES = await pedir('stories').catch(() => []);
      AGENDA = await pedir('agenda').catch(() => AGENDA); await lerMarcos(); desenharTudo();
      if (!sozinho) aviso('Números atualizados (do Master).');
    } else if (!sozinho) aviso(EST.pacote?.erro || 'Você já tem os números mais novos do Master.', !!EST.pacote?.erro);
  } catch (e) { if (!sozinho) aviso(e.message, true); }
  desenharNuvem();
}
function desenharNuvem() {
  if (!EST) return;
  desenharVitrine();
  const n = EST.nuvem || {}, pk = EST.pacote || {};
  const quando = d => d ? new Date(d).toLocaleString('pt-BR', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' }) : '';
  // Master (Conexões)
  const ps = $('#pkStatus');
  if (ps) {
    if (!n.fonte) { ps.textContent = '○ Este computador não está ligado à nuvem da paróquia (ligue a Secretaria ou o MiguelAngelus, ou use o 📅 da agenda)'; ps.className = 'status falta'; }
    else if (pk.erro) { ps.textContent = '⚠ ' + pk.erro; ps.className = 'status falta'; }
    else if (pk.enviado) { ps.textContent = '● Números na nuvem: ' + quando(pk.enviado); ps.className = 'status ok'; }
    else { ps.textContent = '○ Ainda não mandou (vai depois da próxima coleta)'; ps.className = 'status falta'; }
  }
  // Cliente (☁ Nuvem)
  const st = $('#nvStatus'); if (!st) return;
  if (n.fonte) { st.textContent = '● Ligado à nuvem da paróquia' + (n.propria ? (n.conta ? ': ' + n.conta : '') : ' (pelo acesso da ' + n.fonte + ' deste computador)'); st.className = 'status ok'; }
  else { st.textContent = '○ Ainda não ligado'; st.className = 'status falta'; }
  $('#nvExplica').innerHTML = n.fonte ? 'Os números do Master chegam sozinhos ao abrir o programa e de meia em meia hora.'
    : n.temCliente ? 'Clique em <b>Entrar com a conta da paróquia</b> e, no navegador, escolha a <b>conta Google da paróquia</b> (a mesma do MiguelAngelus) e deixe marcada a permissão do Google Drive.'
    : 'Primeiro escolha o <b>arquivo JSON do Google Cloud</b> (o mesmo ID do cliente do MiguelAngelus; peça a quem cuida do Master). Depois entre com a conta Google da paróquia.';
  $('#nvConectar').hidden = !!n.fonte || !n.temCliente;
  $('#nvArquivo').hidden = !!n.fonte;
  $('#nvDesconectar').hidden = !n.propria;
  const pv = $('#nvPacote');
  if (pk.erro) { pv.textContent = '⚠ ' + pk.erro; pv.className = 'status falta'; }
  else if (pk.recebido) { pv.textContent = '● Números de ' + quando(pk.gerado || pk.recebido) + ' (buscados ' + haQuanto(pk.recebido) + ')'; pv.className = 'status ok'; }
  else { pv.textContent = '○ Ainda não chegou nenhum número do Master'; pv.className = 'status falta'; }
}
async function trocarModo(modo, pergunta) {
  if (pergunta && !confirm(pergunta)) return;
  try { EST = await pedir('modo', { modo }); $('#dlgModo').hidden = true; location.reload(); } catch (e) { aviso(e.message, true); }
}
$$('#dlgModo [data-modo]').forEach(b => b.onclick = () => trocarModo(b.dataset.modo));
$('#pkVirarCliente').onclick = () => trocarModo('cliente', 'Trocar este computador para CLIENTE?\n\nEle deixa de coletar e de publicar (a fila de publicação para) e passa a ler os números do Master pela nuvem. As conexões com as redes continuam guardadas, para voltar a ser Master depois.');
$('#nvVirarMaster').onclick = () => trocarModo('master', 'Trocar este computador para MASTER?\n\nO Master se liga às redes (YouTube, Facebook e Instagram), coleta, publica e manda os números para a nuvem. Deve haver só um Master na paróquia.');
$('#pkEnviar').onclick = async () => { try { EST = await trabalhar('Mandando os números para a nuvem…', () => pedir('pacoteEnviar')); desenharNuvem(); aviso(EST.pacote?.erro || 'Números na nuvem.', !!EST.pacote?.erro); } catch (e) { aviso(e.message, true); } };
$('#btnReceber').onclick = $('#nvReceber').onclick = () => receber(false);
const entrarNuvem = async tipo => {
  try {
    EST = await trabalhar('Termine o login no navegador: escolha a conta Google da paróquia e deixe marcada a permissão do Google Drive…', () => pedir(tipo));
    desenharNuvem();
    if (EST.nuvem?.fonte) { aviso('Ligado à nuvem da paróquia.'); receber(false); }
  } catch (e) { aviso(e.message, true); EST = await pedir('estado').catch(() => EST); desenharNuvem(); }
};
$('#nvConectar').onclick = () => entrarNuvem('nuvemConectar');
$('#nvArquivo').onclick = () => entrarNuvem('nuvemArquivoCliente');
$('#nvDesconectar').onclick = async () => { if (!confirm('Desligar este computador da nuvem da paróquia?')) return; try { EST = await pedir('nuvemDesconectar'); desenharNuvem(); } catch (e) { aviso(e.message, true); } };
// (30/12/2026) 📱 vitrine das contas que não são a principal: o Drive DESTA conta, para o site do Clara Press
function desenharVitrine() {
  const c = $('#vtCartao'); if (!c || !EST?.conta) return;
  c.hidden = EST.conta.principal || EST.modo === 'cliente'; if (c.hidden) return;
  const v = EST.vitrine || {}, n = EST.nuvem || {};
  const quando = d => d ? new Date(d).toLocaleString('pt-BR', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' }) : '';
  const st = $('#vtStatus');
  if (!v.drive) { st.textContent = '○ O Google Drive desta conta ainda não está ligado: o site não recebe as redes'; st.className = 'status falta'; }
  else if (v.erro) { st.textContent = '⚠ ' + v.erro; st.className = 'status falta'; }
  else if (v.enviado) { st.textContent = '● ' + (v.total || 0) + ' postagens no Drive' + (v.contaDrive ? ' de ' + v.contaDrive : '') + ': ' + quando(v.enviado); st.className = 'status ok'; }
  else { st.textContent = '● Drive ligado' + (v.contaDrive ? ' (' + v.contaDrive + ')' : '') + '; a lista vai depois da próxima coleta ou em ⬆ Mandar agora'; st.className = 'status ok'; }
  $('#vtExplica').innerHTML = v.drive ? '' : n.temCliente
    ? 'Clique em <b>Ligar ao Google Drive desta conta</b> e, no navegador, escolha a <b>conta Google destas redes</b> (não a da paróquia) e deixe marcada a permissão do Google Drive.'
    : 'Primeiro escolha o <b>arquivo JSON do Google Cloud</b> (o ID do cliente de "App para computador"). Depois entre com a conta Google destas redes.';
  $('#vtCodigoCaixa').hidden = !v.codigo; $('#vtCodigo').textContent = v.codigo || '';
  $('#vtConectar').hidden = !!v.drive || !n.temCliente; $('#vtArquivo').hidden = !!v.drive;
  $('#vtMandar').hidden = !v.drive; $('#vtDesligar').hidden = !v.drive;
}
const mandarVitrine = async () => {
  try { EST = await trabalhar('Mandando a lista das redes para o Drive desta conta…', () => pedir('vitrineMandar')); desenharVitrine(); aviso(EST.vitrine?.erro || 'Lista das redes no Drive desta conta.', !!EST.vitrine?.erro); }
  catch (e) { aviso(e.message, true); }
};
const ligarVitrine = async tipo => {
  try {
    EST = await trabalhar('Termine o login no navegador: escolha a conta Google destas redes e deixe marcada a permissão do Google Drive…', () => pedir(tipo));
    desenharVitrine();
    if (EST.vitrine?.drive) await mandarVitrine();
  } catch (e) { aviso(e.message, true); EST = await pedir('estado').catch(() => EST); desenharVitrine(); }
};
$('#vtConectar').onclick = () => ligarVitrine('nuvemConectar');
$('#vtArquivo').onclick = () => ligarVitrine('nuvemArquivoCliente');
$('#vtMandar').onclick = mandarVitrine;
$('#vtCopiar').onclick = async () => { try { await navigator.clipboard.writeText($('#vtCodigo').textContent); aviso('Código da vitrine copiado. Cole no Clara Press: ⚙ Dados do site › 📱 Nas redes.'); } catch (e) { aviso('Não deu para copiar: selecione o código e use Ctrl+C.', true); } };
$('#vtDesligar').onclick = async () => {
  if (!confirm('Desligar o Google Drive desta conta?\n\nO site para de receber as postagens novas das redes (o que já está no site continua). O arquivo no Drive não é apagado.')) return;
  try { EST = await pedir('nuvemDesconectar'); desenharVitrine(); } catch (e) { aviso(e.message, true); }
};
(function esperarVitrine() { if (!EST?.conta) return setTimeout(esperarVitrine, 400); desenharVitrine(); })();
function dadosRede(r = REDE) { return r === 'youtube' ? YT : r === 'facebook' ? META?.fb : r === 'tiktok' ? META?.tt : META?.ig; }
function mostrarQuando() { const d = dadosRede(); $('#quando').textContent = d?.coletado ? 'Coletado ' + haQuanto(d.coletado) : ''; }
$('#btnColetar').onclick = () => coletar(false);

function desenharTudo() {
  mostrarQuando();
  desenharConexoes();
  desenharPainel();
  desenharMetas();
  desenharComentarios();
  atualizarAlertas();
  if (!$('section[data-aba="inteligencia"]').hidden) desenharInteligencia();
}

// ------------------------------------------------------------ conexões
function desenharConexoes() {
  const y = EST?.yt || {};
  const st = $('#ytStatus');
  if (y.conectado) { st.textContent = '● Conectado: ' + (y.conta || 'canal do YouTube'); st.className = 'status ok'; }
  else if (y.entrando) { st.textContent = '… esperando o login no navegador'; st.className = 'status falta'; }
  else { st.textContent = '○ Não conectado'; st.className = 'status falta'; }
  $('#ytPasso1').classList.toggle('feito', !!y.temCliente);
  $('#ytPasso2').classList.toggle('feito', !!y.conectado);
  $('#ytCast').hidden = !y.castDisponivel;
  $('#ytConectar').disabled = !y.temCliente || EST.demo;
  $('#ytConectar').textContent = y.conectado ? 'Conectar de novo' : 'Conectar o YouTube';
  $('#ytDesconectar').hidden = !y.conectado || EST.demo;
  $('#ytCast').disabled = $('#ytArquivo').disabled = !!EST.demo;
  desenharConexoesMeta();
  desenharConexoesR2();
  desenharConexoesTt();
  desenharAgenda();
}
$('#ytCast').onclick = async () => { try { EST = await pedir('ytUsarCast'); desenharConexoes(); aviso('ID do cliente copiado do MiguelAngelus Cast. Agora conecte com a conta do canal.'); } catch (e) { aviso(e.message, true); } };
$('#ytArquivo').onclick = async () => { try { EST = await pedir('ytArquivoCliente'); desenharConexoes(); } catch (e) { aviso(e.message, true); } };
$('#ytConectar').onclick = async () => {
  try {
    await trabalhar('Termine o login no navegador (escolha a conta do canal e deixe todas as permissões marcadas — a de "editar e excluir" é só para o programa ler os comentários)…', () => pedir('ytConectar'));
    EST = await pedir('estado'); desenharConexoes();
    aviso('YouTube conectado: ' + EST.yt.conta);
    coletar(false);
  } catch (e) { aviso(e.message, true); EST = await pedir('estado').catch(() => EST); desenharConexoes(); }
};
$('#ytDesconectar').onclick = async () => {
  if (!confirm('Desconectar o YouTube?\n\nO acesso é retirado também do lado do Google e os números guardados neste computador são apagados (regra do YouTube). Para voltar, é só conectar de novo e coletar.')) return;
  try { EST = await pedir('ytDesconectar'); YT = null; desenharTudo(); aviso('YouTube desconectado.'); } catch (e) { aviso(e.message, true); }
};

function desenharConexoesMeta() {
  const m = EST?.meta || {};
  const st = $('#metaStatus');
  if (m.conectado) {
    st.textContent = '● Conectado: Página ' + m.pagina + (m.temInstagram ? ' · Instagram @' + m.instagram : ' · (a Página não tem Instagram ligado)');
    st.className = 'status ok';
  } else { st.textContent = '○ Não conectado'; st.className = 'status falta'; }
  $('#metaPasso1').classList.toggle('feito', !!m.temSegredo);
  $('#metaPasso2').classList.toggle('feito', !!m.conectado);
  $('#metaSegredo').placeholder = m.temSegredo ? 'guardada (cole de novo só se trocar)' : '32 letras e números';
  $('#metaConectar').disabled = !m.temSegredo || EST.demo;
  $('#metaConectar').textContent = m.conectado ? 'Conectar de novo' : 'Conectar Facebook e Instagram';
  $('#metaDesconectar').hidden = !m.conectado;
  $('#metaPasso3').classList.toggle('feito', !!m.configPublicar);
  $('#metaConfigPublicar').placeholder = m.configPublicar ? 'guardado (cole de novo só se trocar; vazio e Guardar = tirar)' : 'ID da configuração (só números)';
  const sel = $('#metaPagina');
  sel.hidden = !(m.conectado && (m.paginas || []).length > 1);
  sel.innerHTML = (m.paginas || []).map(p => `<option value="${esc(p.id)}"${p.nome === m.pagina ? ' selected' : ''}>${esc(p.nome)}</option>`).join('');
}
// (1.0.6) R2: endereço temporário para os Reels longos do Instagram
function desenharConexoesR2() {
  const r = EST?.r2 || {};
  const st = $('#r2Status');
  if (r.configurado) { st.textContent = '● Pronto: os Reels do Instagram vão pelo R2 (bucket ' + r.bucket + ')'; st.className = 'status ok'; }
  else { st.textContent = '○ Sem o R2: só Reels de até ~35 s passam no Instagram'; st.className = 'status falta'; }
  $('#r2Passo1').classList.toggle('feito', !!r.configurado);
  $('#r2Chave').placeholder = r.configurado ? 'guardada (cole de novo só se trocar)' : 'Access Key ID (32)';
  $('#r2Segredo').placeholder = r.configurado ? 'guardado' : 'Secret Access Key (64)';
  $('#r2Tirar').hidden = !r.configurado;
  if (r.bucket) $('#r2BucketNome').textContent = r.bucket;
}
$('#r2Salvar').onclick = async () => {
  try {
    EST = await trabalhar('Conferindo as chaves no R2…', () => pedir('r2Definir', { chave: $('#r2Chave').value, segredo: $('#r2Segredo').value, conta: $('#r2Conta').value, bucket: $('#r2Bucket').value, publico: $('#r2Publico').value }));
    $('#r2Chave').value = ''; $('#r2Segredo').value = ''; desenharConexoesR2();
    aviso('R2 conferido: os próximos Reels do Instagram vão inteiros.');
  } catch (e) { aviso(e.message, true); }
};
$('#r2Tirar').onclick = async () => {
  if (!confirm('Tirar as chaves do R2?\n\nSem elas, o Instagram só aceita Reels de até ~35 segundos.')) return;
  try { EST = await pedir('r2Tirar'); desenharConexoesR2(); aviso('Chaves do R2 retiradas.'); } catch (e) { aviso(e.message, true); }
};

$('#metaSalvarSegredo').onclick = async () => {
  try { EST = await pedir('metaSegredo', { segredo: $('#metaSegredo').value }); $('#metaSegredo').value = ''; desenharConexoesMeta(); aviso('Chave guardada (cifrada neste computador). Agora conecte.'); }
  catch (e) { aviso(e.message, true); }
};
$('#metaSalvarConfig').onclick = async () => {
  try { EST = await pedir('metaConfigPublicar', { id: $('#metaConfigPublicar').value }); $('#metaConfigPublicar').value = ''; desenharConexoesMeta(); aviso(EST.meta.configPublicar ? 'Guardado. Agora clique em Conectar de novo e aceite as permissões de publicar.' : 'Configuração de publicação retirada.'); }
  catch (e) { aviso(e.message, true); }
};
$('#metaAbrirPainel').onclick = () => pedir('abrir', { url: 'https://developers.facebook.com/apps/1808156350298519/settings/basic/' });
$('#metaConectar').onclick = async () => {
  try {
    await trabalhar('Entre no Facebook na janela que abriu…', () => pedir('metaConectar'));
    EST = await pedir('estado'); desenharConexoesMeta();
    aviso('Conectado: ' + EST.meta.pagina + (EST.meta.temInstagram ? ' e @' + EST.meta.instagram : ''));
    coletar(false);
  } catch (e) { aviso(e.message, true); EST = await pedir('estado').catch(() => EST); desenharConexoesMeta(); }
};
$('#metaPagina').onchange = async () => { try { EST = await pedir('metaEscolher', { id: $('#metaPagina').value }); META = { ...META, fb: null, ig: null }; desenharTudo(); coletar(false); } catch (e) { aviso(e.message, true); } };
$('#metaDesconectar').onclick = async () => {
  if (!confirm('Desconectar o Facebook e o Instagram?\n\nO acesso do app é retirado e os números guardados neste computador são apagados. Para voltar, é só conectar de novo.')) return;
  try { EST = await pedir('metaDesconectar'); META = { ...META, fb: null, ig: null }; desenharTudo(); aviso('Facebook e Instagram desconectados.'); } catch (e) { aviso(e.message, true); }
};

// ------------------------------------------------------------ (25/12/2026) TikTok
function desenharConexoesTt() {
  const t = EST?.tt || {}, st = $('#ttStatus'); if (!st) return;
  if (t.conectado) { st.textContent = '● Conectado' + (t.conta ? ': ' + t.conta : ''); st.className = 'status ok'; }
  else { st.textContent = '○ Não conectado'; st.className = 'status falta'; }
  $('#ttPasso1').classList.toggle('feito', !!t.temApp);
  $('#ttPasso2').classList.toggle('feito', !!t.conectado);
  $('#ttChave').placeholder = t.temApp ? 'guardada (cole de novo só se trocar)' : 'Client key';
  $('#ttSegredo').placeholder = t.temApp ? 'guardada' : 'Client secret';
  $('#ttConectar').disabled = !t.temApp || EST.demo;
  $('#ttConectar').textContent = t.conectado ? 'Conectar de novo' : 'Conectar o TikTok';
  $('#ttDesconectar').hidden = !t.conectado;
}
$('#ttSalvar').onclick = async () => {
  try { EST = await pedir('ttApp', { chave: $('#ttChave').value, segredo: $('#ttSegredo').value }); $('#ttChave').value = $('#ttSegredo').value = ''; desenharConexoesTt(); aviso('Chaves do TikTok guardadas (cifradas neste computador). Agora conecte.'); }
  catch (e) { aviso(e.message, true); }
};
$('#ttAbrirPainel').onclick = () => pedir('abrir', { url: 'https://developers.tiktok.com/apps/' });
$('#ttConectar').onclick = async () => {
  try {
    await trabalhar('Entre no TikTok na janela que abriu (com a conta da paróquia) e clique em Autorizar…', () => pedir('ttConectar'));
    EST = await pedir('estado'); desenharConexoesTt();
    aviso('TikTok conectado' + (EST.tt.conta ? ': ' + EST.tt.conta : '') + '.');
    coletar(false);
  } catch (e) { aviso(e.message, true); EST = await pedir('estado').catch(() => EST); desenharConexoesTt(); }
};
$('#ttDesconectar').onclick = async () => {
  if (!confirm('Desconectar o TikTok?\n\nO acesso do app é retirado e os números do TikTok guardados neste computador são apagados. Para voltar, é só conectar de novo.')) return;
  try { EST = await pedir('ttDesconectar'); META = { ...META, tt: null }; desenharTudo(); aviso('TikTok desconectado.'); } catch (e) { aviso(e.message, true); }
};

// ------------------------------------------------------------ painel
function soma28(dias, desloc) {
  const fatia = dias.slice(Math.max(0, dias.length - 28 - desloc), dias.length - desloc);
  return { views: fatia.reduce((a, d) => a + d.views, 0), min: fatia.reduce((a, d) => a + d.minutos, 0), insc: fatia.reduce((a, d) => a + d.ganhos - d.perdidos, 0), n: fatia.length };
}
function variacao(atual, antes) {
  if (!antes) return '';
  const p = (atual - antes) / Math.abs(antes) * 100;
  return `<span class="${p >= 0 ? 'sobe' : 'desce'}">${p >= 0 ? '▲' : '▼'} ${Math.abs(p).toLocaleString('pt-BR', { maximumFractionDigits: 0 })}%</span> <span class="cinza">vs. 28 dias antes</span>`;
}

$$('.rede[data-rede]').forEach(b => b.onclick = () => { REDE = b.dataset.rede; $$('.rede').forEach(x => x.classList.toggle('sel', x === b)); mostrarQuando(); desenharPainel(); desenharMetas(); });
function desenharPainel() {
  if (REDE !== 'youtube') { $('#painelYt').hidden = true; return desenharMeta(); }
  $('#painelMeta').hidden = true;
  $('#semDadosIco').textContent = '📺'; $('#semDadosTit').textContent = 'Ainda não há números do YouTube.';
  const tem = !!(YT && YT.canal && YT.canal.id);
  $('#semDados').hidden = tem; $('#painelYt').hidden = !tem;
  if (!tem) {
    $('#semDadosTxt').innerHTML = EST?.modo === 'cliente' ? 'Os números vêm do computador <b>Master</b> pela nuvem da paróquia: veja a aba <b>☁ Nuvem</b> e clique em <b>☁ Buscar números</b>.' : EST?.yt?.conectado ? 'O YouTube está conectado. Clique em <b>Coletar agora</b> (no alto) para buscar os números.' : 'Conecte o canal da paróquia na aba <b>Conexões</b> e clique em <b>Coletar agora</b>.';
    return;
  }
  const c = YT.canal;
  $('#canalFoto').src = c.foto || 'icone.svg';
  $('#canalNome').textContent = c.titulo;
  $('#canalSub').textContent = `${num(YT.videos.length)} publicações lidas · canal desde ${new Date(c.criado).getFullYear()}`;
  $('#avisoAnalytics').hidden = !YT.avisoAnalytics;
  $('#avisoAnalytics').textContent = YT.avisoAnalytics ? '⚠ YouTube Analytics: ' + YT.avisoAnalytics : '';

  const dias = YT.dias || [];
  const a = soma28(dias, 0), b = dias.length >= 56 ? soma28(dias, 28) : null;
  $('#cards').innerHTML = [
    ['Inscritos', c.inscritosOcultos ? '—' : curto(c.inscritos), dias.length ? `<span class="${a.insc >= 0 ? 'sobe' : 'desce'}">${a.insc >= 0 ? '+' : ''}${num(a.insc)}</span> <span class="cinza">nos últimos 28 dias</span>` : ''],
    ['Visualizações (28 dias)', dias.length ? curto(a.views) : '—', b ? variacao(a.views, b.views) : ''],
    ['Horas assistidas (28 dias)', dias.length ? curto(a.min / 60) : '—', b ? variacao(a.min, b.min) : ''],
    ['Visualizações no total', curto(c.visualizacoes), `<span class="cinza">${num(c.videos)} vídeos no canal</span>`],
  ].map(([r, n, v]) => `<div class="card"><div class="rot">${r}</div><div class="num">${n}</div><div class="var">${v}</div></div>`).join('');

  grafDias(dias);
  const pt = (YT.porTipo28 || []).filter(t => NOME_TIPOS[t.tipo]);
  const maxT = Math.max(1, ...pt.map(t => t.views));
  $('#porTipo').innerHTML = pt.length ? pt.sort((x, y) => y.views - x.views).map(t =>
    `<div class="tipo-linha"><span>${NOME_TIPOS[t.tipo]}</span><div class="tipo-barra" style="width:${Math.max(2, t.views / maxT * 100)}%"></div><span class="n">${curto(t.views)}</span></div>
     <div class="dica" style="margin:-6px 0 8px 88px">${curto(t.minutos / 60)} h assistidas</div>`).join('')
    : '<p class="cinza">Sem dados do Analytics por tipo.</p>';
  desenharTabela();
}

function grafDias(dias) {
  const el = $('#grafDias');
  if (!dias.length) { el.innerHTML = '<p class="cinza">Sem dados do Analytics ainda.</p>'; return; }
  const W = 900, H = 220, m = { l: 44, r: 8, t: 10, b: 22 };
  const max = Math.max(1, ...dias.map(d => d.views));
  const bw = (W - m.l - m.r) / dias.length;
  const y = v => H - m.b - v / max * (H - m.t - m.b);
  let s = `<svg viewBox="0 0 ${W} ${H}" preserveAspectRatio="none">`;
  for (const f of [0, .5, 1]) s += `<text x="${m.l - 6}" y="${y(max * f) + 4}" text-anchor="end">${curto(max * f)}</text>`;
  dias.forEach((d, i) => {
    const dt = new Date(d.dia + 'T12:00');
    s += `<rect class="barra${dt.getDay() === 0 ? ' dom' : ''}" x="${m.l + i * bw + .5}" y="${y(d.views)}" width="${Math.max(1, bw - 1)}" height="${H - m.b - y(d.views)}"><title>${dt.toLocaleDateString('pt-BR')} (${DIAS3[dt.getDay()]}): ${num(d.views)} visualizações</title></rect>`;
    if (dt.getDate() === 1) s += `<text x="${m.l + i * bw}" y="${H - 6}">${dt.toLocaleDateString('pt-BR', { month: 'short' })}</text>`;
  });
  let pts = [];
  dias.forEach((d, i) => { if (i >= 6) { const mm = media(dias.slice(i - 6, i + 1).map(x => x.views)); pts.push(`${m.l + i * bw + bw / 2},${y(mm)}`); } });
  if (pts.length) s += `<polyline class="linha" points="${pts.join(' ')}"/>`;
  el.innerHTML = s + '</svg><p class="dica">Barras mais claras = domingos.</p>';
}

function filtrados() {
  const tipo = $('#fTipo').value, per = +$('#fPeriodo').value, busca = $('#fBusca').value.trim().toLowerCase();
  const desde = per ? Date.now() - per * 864e5 : 0;
  return (YT?.videos || []).filter(v => (!tipo || v.tipo === tipo) && new Date(v.publicado) >= desde && (!busca || v.titulo.toLowerCase().includes(busca)));
}
function desenharTabela() {
  const l = filtrados();
  const k = ORD.campo, s = ORD.asc ? 1 : -1;
  l.sort((a, b) => (k === 'titulo' || k === 'tipo') ? s * String(a[k]).localeCompare(String(b[k])) : k === 'publicado' ? s * (new Date(a.publicado) - new Date(b.publicado)) : s * ((a[k] || 0) - (b[k] || 0)));
  $$('#tabela th').forEach(th => { th.classList.toggle('ord', th.dataset.ord === k); th.classList.toggle('asc', th.dataset.ord === k && ORD.asc); });
  $('#tabela tbody').innerHTML = l.map(v => `<tr data-id="${esc(v.id)}">
    <td><img src="${esc(v.miniatura)}" alt="" loading="lazy" onerror="this.style.visibility='hidden'"></td>
    <td class="tit">${esc(v.titulo)}${v.privacidade && v.privacidade !== 'public' ? `<span class="selo priv">${v.privacidade === 'unlisted' ? 'não listado' : 'privado'}</span>` : ''}</td>
    <td><span class="selo ${v.tipo}" title="${v.tipoEstimado ? 'tipo estimado pela duração' : ''}">${NOME_TIPO[v.tipo] || v.tipo}${v.tipoEstimado && v.tipo === 'short' ? '?' : ''}</span></td>
    <td>${data(v.publicado)}</td><td class="n">${dur(v.duracaoS)}</td>
    <td class="n">${num(v.views)}</td><td class="n">${v.temAnalytics ? pct(v.aPctMedio) : '—'}</td>
    <td class="n">${num(v.curtidas)}</td><td class="n">${num(v.comentarios)}</td><td class="n">${v.temAnalytics ? num(v.aCompartilhamentos) : '—'}</td><td class="n">${v.temAnalytics ? num(v.aInscritos) : '—'}</td></tr>`).join('')
    || '<tr><td colspan="11" class="cinza" style="text-align:center;padding:20px">Nenhuma publicação neste filtro.</td></tr>';
}
$$('#tabela th[data-ord]').forEach(th => th.onclick = () => {
  ORD = { campo: th.dataset.ord, asc: ORD.campo === th.dataset.ord ? !ORD.asc : (th.dataset.ord === 'titulo' || th.dataset.ord === 'tipo') };
  desenharTabela();
});
['#fTipo', '#fPeriodo'].forEach(s => $(s).onchange = desenharTabela);
$('#fBusca').oninput = desenharTabela;
$('#tabela tbody').onclick = e => { const tr = e.target.closest('tr[data-id]'); if (tr) abrirDetalhe(tr.dataset.id); };

async function abrirDetalhe(id) {
  const v = YT.videos.find(x => x.id === id); if (!v) return;
  const irmaos = YT.videos.filter(x => x.tipo === v.tipo);
  const med = mediana(irmaos.map(x => x.views));
  const rel = med ? v.views / med : 0;
  const link = v.tipo === 'short' ? 'https://www.youtube.com/shorts/' + v.id : 'https://www.youtube.com/watch?v=' + v.id;
  $('#detalheCorpo').innerHTML = `
    <div class="det-topo"><img src="${esc(v.miniatura)}" alt="">
      <div><h2>${esc(v.titulo)}</h2>
        <p class="cinza"><span class="selo ${v.tipo}">${NOME_TIPO[v.tipo]}</span> · ${data(v.publicado)} · ${dur(v.duracaoS)}</p>
        <p>${med ? `${rel >= 1 ? '<span class="sobe">' : '<span class="desce">'}${rel.toLocaleString('pt-BR', { maximumFractionDigits: 1 })}×</span> a mediana dos ${NOME_TIPOS[v.tipo].toLowerCase()} do canal (${num(med)} visualizações) <span class="dica">— cálculo do Clara Mídias</span>` : ''}</p>
        <div class="botoes"><button type="button" data-url="${link}">Abrir no YouTube ↗</button><button type="button" data-url="https://studio.youtube.com/video/${esc(v.id)}/analytics">YouTube Studio ↗</button></div>
      </div></div>
    <div class="det-num">
      <div>Visualizações<b>${num(v.views)}</b></div>
      <div>% assistido em média<b>${v.temAnalytics ? pct(v.aPctMedio) : '—'}</b></div>
      <div>Tempo médio assistido<b>${v.temAnalytics ? dur(v.aDuracaoMedia) : '—'}</b></div>
      <div>Horas assistidas<b>${v.temAnalytics ? num(v.aMinutos / 60) : '—'}</b></div>
      <div>Curtidas<b>${num(v.curtidas)}</b></div>
      <div>Comentários<b>${num(v.comentarios)}</b></div>
      <div>Compartilhamentos<b>${v.temAnalytics ? num(v.aCompartilhamentos) : '—'}</b></div>
      <div>Inscritos ganhos<b>${v.temAnalytics ? num(v.aInscritos) : '—'}</b></div>
      <div>Tags<b>${num(v.tags)}</b></div>
      <div>Descrição<b>${num(v.tamDescricao)} letras</b></div>
    </div>
    ${htmlArranque('youtube', v, irmaos, 'visualizações')}
    <h3>Retenção: quantos ainda estavam assistindo em cada ponto do vídeo</h3><div id="detRet" class="graf"><p class="cinza">carregando…</p></div>
    <h3>Visualizações a cada coleta</h3><div id="detCurva" class="graf"><p class="cinza">carregando…</p></div>`;
  $$('#detalheCorpo [data-url]').forEach(b => b.onclick = () => pedir('abrir', { url: b.dataset.url }));
  $('#detalhe').hidden = false;
  desenharRetencao(v);
  try {
    const c = await pedir('curva', { id });
    const el = $('#detCurva');
    if (c.length < 2) { el.innerHTML = '<p class="cinza">A curva aparece depois de algumas coletas (o programa coleta sozinho a cada 6 horas enquanto está aberto).</p>'; return; }
    const W = 860, H = 180, m = { l: 50, r: 10, t: 10, b: 22 };
    const t0 = new Date(c[0].t), t1 = new Date(c[c.length - 1].t), max = Math.max(1, ...c.map(p => p.v));
    const x = t => m.l + (new Date(t) - t0) / Math.max(1, t1 - t0) * (W - m.l - m.r), y = v => H - m.b - v / max * (H - m.t - m.b);
    el.innerHTML = `<svg viewBox="0 0 ${W} ${H}" preserveAspectRatio="none" style="height:180px">
      <text x="${m.l - 6}" y="${y(max) + 4}" text-anchor="end">${curto(max)}</text><text x="${m.l - 6}" y="${y(0)}" text-anchor="end">0</text>
      <polyline class="linha" points="${c.map(p => `${x(p.t)},${y(p.v)}`).join(' ')}"/>
      <text x="${m.l}" y="${H - 4}">${t0.toLocaleDateString('pt-BR')}</text><text x="${W - m.r}" y="${H - 4}" text-anchor="end">${t1.toLocaleDateString('pt-BR')}</text></svg>`;
  } catch (e) { $('#detCurva').innerHTML = `<p class="cinza">${esc(e.message)}</p>`; }
}

async function desenharRetencao(v) {
  const el = $('#detRet');
  try {
    const bruto = await pedir('retencao', { id: v.id });
    // com poucas visualizações a curva do YouTube é "serrilhada": suaviza com a média de 5 pontos vizinhos
    const r = bruto.map((p, i) => { const viz = bruto.slice(Math.max(0, i - 2), i + 3); return [p[0], i === 0 ? p[1] : viz.reduce((s, q) => s + q[1], 0) / viz.length]; });
    if (r.length < 5) { el.innerHTML = '<p class="cinza">O YouTube ainda não tem a curva de retenção deste vídeo (precisa de algumas visualizações e 1 a 2 dias).</p>'; return; }
    const W = 860, H = 190, m = { l: 44, r: 10, t: 10, b: 24 }, max = Math.max(1, ...r.map(p => p[1]));
    const x = f => m.l + f * (W - m.l - m.r), y = f => H - m.b - f / max * (H - m.t - m.b);
    // onde mais gente saiu: maior queda entre pontos vizinhos (fora do começo e do fim, onde a saída é natural)
    let qi = -1, q = 0; for (let i = 3; i < r.length; i++) { if (r[i][0] < 0.05 || r[i][0] > 0.93) continue; const d = r[i - 3][1] - r[i][1]; if (d > q) { q = d; qi = i; } }
    if (q < 0.04 || (v.views || 0) < 300) qi = -1;   // queda pequena ou poucas visualizações: não aponta nada
    const meio = r.find(p => p[0] >= 0.5), fim = r[r.length - 1];
    const tempo = f => dur(Math.round(f * (v.duracaoS || 0)));
    el.innerHTML = `<svg viewBox="0 0 ${W} ${H}" preserveAspectRatio="none" style="height:190px">
      <text x="${m.l - 6}" y="${y(max) + 4}" text-anchor="end">${Math.round(max * 100)}%</text><text x="${m.l - 6}" y="${y(0)}" text-anchor="end">0</text>
      <polyline class="linha" points="${r.map(p => `${x(p[0])},${y(p[1])}`).join(' ')}"/>
      ${qi > 0 ? `<line x1="${x(r[qi][0])}" x2="${x(r[qi][0])}" y1="${m.t}" y2="${H - m.b}" style="stroke:#e8846b;stroke-width:1.5" stroke-dasharray="4 3"/>` : ''}
      <text x="${m.l}" y="${H - 6}">início</text><text x="${x(0.5)}" y="${H - 6}" text-anchor="middle">${tempo(0.5)}</text><text x="${W - m.r}" y="${H - 6}" text-anchor="end">${tempo(1)}</text></svg>
      <p class="dica">${meio ? `Na metade (${tempo(0.5)}), ${Math.round(meio[1] * 100)}% de quem começou ainda assistia; no fim, ${Math.round(fim[1] * 100)}%.` : ''}
      ${qi > 0 ? ` A maior saída foi por volta de <b>${tempo(r[qi][0])}</b> (linha laranja) — vale ver o que acontecia nesse momento.` : ''}${max > 1.05 ? ' Acima de 100% = gente que voltou e assistiu de novo aquele trecho.' : ''} Números do YouTube Analytics.</p>`;
  } catch (e) { el.innerHTML = `<p class="cinza">${esc(e.message)}</p>`; }
}

// ------------------------------------------------------------ inteligência (cálculos do Clara Mídias)
const FAIXAS = [['madrugada (0–5h)', 0, 5], ['manhã (6–11h)', 6, 11], ['tarde (12–17h)', 12, 17], ['noite (18–23h)', 18, 23]];
function faixa(h) { return FAIXAS.find(f => h >= f[1] && h <= f[2])[0]; }
// ---- calendário litúrgico (só datas: tempos e festas; regras do Brasil para Epifania e Ascensão)
function pascoa(a) {
  const b = a % 19, c = Math.floor(a / 100), d = a % 100, e = Math.floor(c / 4), f = c % 4, g = Math.floor((c + 8) / 25), h = Math.floor((c - g + 1) / 3),
    i = (19 * b + c - e - h + 15) % 30, k = Math.floor(d / 4), l = d % 4, m = (32 + 2 * f + 2 * k - i - l) % 7, n = Math.floor((b + 11 * i + 22 * m) / 451),
    x = i + m - 7 * n + 114;
  return new Date(a, Math.floor(x / 31) - 1, (x % 31) + 1);
}
const LIT = new Map();
function anoLit(a) {
  if (LIT.has(a)) return LIT.get(a);
  const dd = (b, n) => new Date(b.getFullYear(), b.getMonth(), b.getDate() + n);
  const P = pascoa(a), natal = new Date(a, 11, 25);
  const advento = dd(natal, -(natal.getDay() || 7) - 21);
  let epif = new Date(a, 0, 2); while (epif.getDay() !== 0) epif = dd(epif, 1);
  const batismo = epif.getDate() >= 7 ? dd(epif, 1) : dd(epif, 7);
  const festas = [[0, 1], [1, 2], [2, 19], [4, 1], [5, 29], [7, 15], [9, 12], [10, 1], [10, 2], [11, 8], [11, 25]].map(([m, d]) => new Date(a, m, d))
    .concat([epif, dd(P, -46), dd(P, -7), dd(P, -3), dd(P, -2), P, dd(P, 42), dd(P, 49), dd(P, 56), dd(P, 60), dd(P, 68), dd(advento, -7)]);
  const r = { P, advento, natal, batismo, cinzas: dd(P, -46), ramos: dd(P, -7), pentecostes: dd(P, 49), festas: new Set(festas.map(x => x.toDateString())) };
  LIT.set(a, r); return r;
}
const TEMPOS = ['Advento', 'Natal', 'Tempo Comum', 'Quaresma', 'Semana Santa', 'Páscoa'];
const NO_TEMPO = { 'Advento': 'No Advento', 'Natal': 'No tempo do Natal', 'Tempo Comum': 'No Tempo Comum', 'Quaresma': 'Na Quaresma', 'Semana Santa': 'Na Semana Santa', 'Páscoa': 'No tempo pascal' };
function tempoLit(quando) {
  const t = new Date(quando), x = new Date(t.getFullYear(), t.getMonth(), t.getDate()), L = anoLit(x.getFullYear());
  if (x >= L.natal || x <= L.batismo) return 'Natal';
  if (x >= L.advento) return 'Advento';
  if (x >= L.cinzas && x < L.ramos) return 'Quaresma';
  if (x >= L.ramos && x < L.P) return 'Semana Santa';
  if (x >= L.P && x <= L.pentecostes) return 'Páscoa';
  return 'Tempo Comum';
}
function festaPerto(quando) {   // no dia de uma festa/solenidade ou na véspera
  const t = new Date(quando), x = new Date(t.getFullYear(), t.getMonth(), t.getDate()), y = new Date(x.getFullYear(), x.getMonth(), x.getDate() + 1);
  return anoLit(x.getFullYear()).festas.has(x.toDateString()) || anoLit(y.getFullYear()).festas.has(y.toDateString());
}
function sugLiturgia(sug, nome, porTempo, porFesta, geral, verbo) {
  const tl = melhorDe(porTempo, geral, 3); if (tl) sug.push(`${NO_TEMPO[tl.k]}, <b>${nome}</b> ${verbo}: mediana de ${curto(tl.med)} contra ${curto(geral)} no geral.`);
  const fe = porFesta.find(f => f.k === 'festa ou véspera');
  if (fe && fe.n >= 3 && geral && fe.med >= geral * 1.25) sug.push(`<b>${nome}</b> em dia de festa ou solenidade (ou na véspera) ${verbo}: mediana de ${curto(fe.med)} — vale preparar essas datas com antecedência.`);
}

function grupos(lista, chave, ordem) {
  const g = new Map();
  for (const v of lista) { const k = chave(v); if (k == null) continue; if (!g.has(k)) g.set(k, []); g.get(k).push(v); }
  let r = [...g.entries()].map(([k, vs]) => ({ k, n: vs.length, med: mediana(vs.map(v => v.views)), pct: media(vs.filter(v => v.temAnalytics).map(v => v.aPctMedio)) }));
  if (ordem) r.sort((a, b) => ordem.indexOf(a.k) - ordem.indexOf(b.k));
  return r;
}
function miniGrafico(titulo, linhas, campo = 'med', fmt = curto, minN = 2) {
  const ok = linhas.filter(l => l.n >= minN);
  if (ok.length < 2) return '';
  const max = Math.max(1, ...ok.map(l => l[campo]));
  const melhor = ok.reduce((a, b) => b[campo] > a[campo] ? b : a);
  return `<div class="mini"><h3>${titulo}</h3>${linhas.map(l => `<div class="lin"><span>${esc(l.k)}</span>
    <div class="tr${l === melhor ? ' melhor' : ''}" style="width:${l.n >= minN ? Math.max(3, l[campo] / max * 100) : 0}%"></div>
    <span class="n">${l.n >= minN ? fmt(l[campo]) : '—'} <small>(${l.n})</small></span></div>`).join('')}</div>`;
}
// ------------------------------------------------------------ evolução de cada post (marcos de 1 h, 6 h, 24 h, 7 e 30 dias)
let MARCOS = null;
const ROT_MARCOS = ['1 h', '6 h', '24 h', '7 dias', '30 dias'];
async function lerMarcos() { MARCOS = await pedir('marcos').catch(() => MARCOS); }
function marcosDe(rede, id) { return MARCOS?.[rede]?.[id] || null; }
// mediana de cada marco num grupo de posts (para o miniGrafico)
function linhasArranque(rede, lista) {
  return ROT_MARCOS.map((k, i) => { const vs = lista.map(p => marcosDe(rede, p.id)?.[i]).filter(v => v != null); return { k, n: vs.length, med: mediana(vs) }; });
}
function miniArranque(rede, lista) { return miniGrafico('Arranque: mediana em cada marco', linhasArranque(rede, lista), 'med', curto, 3); }
// "quanto do número de 7 dias já veio nas primeiras 24 h" (só com 3 ou mais posts com os dois marcos)
function sugArranque(sug, rede, lista, nome) {
  const r = lista.map(p => marcosDe(rede, p.id)).filter(m => m && m[2] != null && m[3] > 0).map(m => m[2] / m[3] * 100);
  if (r.length < 3) return;
  const p = mediana(r);
  if (p >= 70) sug.push(`<b>${nome}</b>: ${pct(p)} do resultado de 7 dias chega nas <b>primeiras 24 horas</b> — o que vale é divulgar logo ao publicar (grupos, avisos da missa).`);
  else if (p <= 45) sug.push(`<b>${nome}</b> continuam crescendo depois do primeiro dia: só ${pct(p)} do resultado de 7 dias vem nas primeiras 24 h — vale lembrar o link de novo nos dias seguintes.`);
}
// quadro do detalhe: o número em cada marco e quanto isso é da mediana dos posts do mesmo tipo
function htmlArranque(rede, p, irmaos, unidade) {
  const m = marcosDe(rede, p.id);
  const dica = '<p class="dica">Os marcos aparecem para as publicações acompanhadas desde que saíram: com o programa aberto, os posts das últimas 72 horas são relidos de hora em hora.</p>';
  if (!m) return `<h3>Arranque: ${unidade} com 1 h, 6 h, 24 h, 7 e 30 dias</h3><p class="cinza">Ainda sem marcos para esta publicação.</p>${dica}`;
  const cel = ROT_MARCOS.map((k, i) => {
    if (m[i] == null) return `<div>${k}<b>—</b></div>`;
    const viz = irmaos.filter(x => x.id !== p.id).map(x => marcosDe(rede, x.id)?.[i]).filter(v => v != null);
    const med = viz.length >= 3 ? mediana(viz) : 0, rel = med ? m[i] / med : 0;
    return `<div>${k}<b>${num(m[i])}</b>${rel ? `<small class="${rel >= 1 ? 'sobe' : 'desce'}">${rel.toLocaleString('pt-BR', { maximumFractionDigits: 1 })}× a mediana</small>` : ''}</div>`;
  }).join('');
  return `<h3>Arranque: ${unidade} com 1 h, 6 h, 24 h, 7 e 30 dias</h3><div class="det-num marcos">${cel}</div>${dica}`;
}
// de hora em hora: relê os posts recentes; se saiu publicação nova, faz a coleta completa
async function acompanhar() {
  if ($('#btnColetar').disabled || !(EST?.yt?.conectado || EST?.meta?.conectado)) return;
  try {
    const r = await pedir('acompanhar');
    if (r?.novos?.length) return coletar(true);
    if (r?.relidos) {
      YT = await pedir('dados'); META = await pedir('dadosMeta'); await lerMarcos();
      if ($('#detalhe').hidden) desenharTudo();
      mandarPacote();
    }
  } catch (e) { /* sem internet: tenta na próxima hora */ }
}

// ------------------------------------------------------------ metas do mês (0.1.3)
let PREFS = { metas: {}, vistos: [], notificados: [] };
function salvarPrefs() { return pedir('prefsSalvar', { prefs: PREFS }).catch(() => { }); }
const MESES = ['janeiro', 'fevereiro', 'março', 'abril', 'maio', 'junho', 'julho', 'agosto', 'setembro', 'outubro', 'novembro', 'dezembro'];
// o que dá para acompanhar em cada rede: [campo, nome]
function camposMeta(rede) {
  const d = dadosRede(rede);
  const alc = rede === 'youtube' ? 'Visualizações' : (d?.dias || []).some(x => x.alcance != null) ? 'Alcance (soma dia a dia)' : 'Visualizações';
  return [['posts', 'Publicações'], ['alcance', alc], ['seguidores', rede === 'youtube' ? 'Inscritos ganhos' : 'Seguidores ganhos']];
}
// resultado de um mês (deslocamento 0 = este mês, -1 = o passado): valor de cada campo e até que dia há números
function resultadoMes(rede, desloc = 0) {
  const d = dadosRede(rede); if (!d) return null;
  const hoje = new Date(), ini = new Date(hoje.getFullYear(), hoje.getMonth() + desloc, 1), fim = new Date(hoje.getFullYear(), hoje.getMonth() + desloc + 1, 1);
  const noMes = s => { const t = new Date(s.length === 10 ? s + 'T12:00' : s); return t >= ini && t < fim; };
  const dias = (d.dias || []).filter(x => noMes(x.dia));
  const r = { diasNoMes: Math.round((fim - ini) / 864e5), ultimoDia: 0, posts: 0, alcance: null, seguidores: null };
  if (rede === 'youtube') {
    r.posts = d.videos.filter(v => noMes(v.publicado) && (!v.privacidade || v.privacidade === 'public')).length;
    if (dias.length) { r.alcance = dias.reduce((a, x) => a + (x.views || 0), 0); r.seguidores = dias.reduce((a, x) => a + (x.ganhos || 0) - (x.perdidos || 0), 0); }
  } else {
    r.posts = d.posts.filter(p => noMes(p.publicado)).length;
    const campo = dias.some(x => x.alcance != null) ? 'alcance' : 'views';
    if (dias.some(x => x[campo] != null)) r.alcance = dias.reduce((a, x) => a + (x[campo] || 0), 0);
    if (dias.some(x => x.seguidores != null)) r.seguidores = dias.reduce((a, x) => a + (x.seguidores || 0), 0);
  }
  r.ultimoDia = dias.length ? new Date(dias[dias.length - 1].dia + 'T12:00').getDate() : 0;
  // mês passado só vale se a rede deu os números do mês inteiro (o Instagram só dá 30 dias de seguidores, por exemplo)
  if (desloc < 0) {
    const cobre = c => dias.filter(x => (rede === 'youtube' && c === 'seguidores' ? x.ganhos : c === 'seguidores' ? x.seguidores : (x.alcance ?? x.views)) != null).length >= r.diasNoMes - 2;
    if (!cobre('alcance')) r.alcance = null;
    if (!cobre('seguidores')) r.seguidores = null;
  }
  r.diaPosts = desloc === 0 ? hoje.getDate() : r.diasNoMes;
  return r;
}
// projeção para o fim do mês, no ritmo atual
function ritmo(r, campo) {
  const v = r[campo]; if (v == null) return null;
  const dia = campo === 'posts' ? r.diaPosts : r.ultimoDia; if (!dia) return null;
  return v / dia * r.diasNoMes;
}
function desenharMetas() {
  const el = $('#metasBloco'); const d = dadosRede(REDE);
  if (!d || EST?.demo) { el.hidden = true; return; }
  el.hidden = false;
  const metas = PREFS.metas?.[REDE] || {}, r = resultadoMes(REDE), mes = MESES[new Date().getMonth()];
  const ativas = camposMeta(REDE).filter(([c]) => metas[c] > 0);
  if (!ativas.length) {
    el.innerHTML = `<div class="bloco-topo"><h2>🎯 Metas de ${mes}</h2><button type="button" class="metas-editar">Definir metas</button></div>
      <p class="cinza">Defina metas do mês (publicações, ${camposMeta(REDE)[1][1].toLowerCase()}, seguidores) para acompanhar o progresso aqui.</p>`;
  } else {
    el.innerHTML = `<div class="bloco-topo"><h2>🎯 Metas de ${mes}</h2><button type="button" class="metas-editar">Mudar metas</button></div>
      <div class="metas-lista">${ativas.map(([c, nome]) => {
        const v = r[c], meta = metas[c], proj = ritmo(r, c);
        if (v == null) return `<div class="meta"><div class="meta-topo"><b>${nome}</b><span class="cinza">sem números ainda</span></div></div>`;
        const p = Math.min(100, v / meta * 100), pp = proj != null ? proj / meta * 100 : null;
        const cls = v >= meta ? 'ok' : pp != null && pp < 80 ? 'risco' : '';
        return `<div class="meta ${cls}"><div class="meta-topo"><b>${nome}</b><span>${num(v)} de ${num(meta)} <span class="cinza">(${pct(v / meta * 100)})</span></span></div>
          <div class="meta-barra"><i style="width:${p}%"></i>${pp != null && pp < 100 ? `<s style="left:${Math.min(100, pp)}%" title="onde chega no ritmo atual"></s>` : ''}</div>
          <div class="dica">${v >= meta ? '✅ meta batida' : proj != null ? `no ritmo atual, chega a ${num(proj)} (${pct(pp)} da meta)` : ''}${c !== 'posts' && r.ultimoDia ? ` · números até o dia ${r.ultimoDia}` : ''}</div></div>`;
      }).join('')}</div>`;
  }
  el.querySelector('.metas-editar').onclick = abrirMetas;
}
function abrirMetas() {
  const campos = ['youtube', 'facebook', 'instagram', 'tiktok'].filter(rd => dadosRede(rd)).map(rd => {
    const pas = resultadoMes(rd, -1), m = PREFS.metas?.[rd] || {};
    return `<fieldset><legend>${rd === 'youtube' ? 'YouTube' : NOME_REDE[rd]}</legend>${camposMeta(rd).map(([c, nome]) => `<label>${nome}
      <input type="number" min="0" step="1" data-rede="${rd}" data-campo="${c}" value="${m[c] || ''}" placeholder="${pas?.[c] != null ? num(pas[c]) : ''}">
      <span class="dica">${pas?.[c] != null ? '(mês passado: ' + num(pas[c]) + ')' : ''}</span></label>`).join('')}</fieldset>`;
  });
  $('#metasCampos').innerHTML = campos.join('') || '<p class="cinza">Colete alguma rede primeiro.</p>';
  $('#dlgMetas').hidden = false;
}
$('#metasSalvar').onclick = async () => {
  const metas = {};
  $$('#metasCampos input').forEach(i => { const v = Math.round(+i.value); if (v > 0) (metas[i.dataset.rede] = metas[i.dataset.rede] || {})[i.dataset.campo] = v; });
  PREFS.metas = metas; await salvarPrefs();
  $('#dlgMetas').hidden = true; desenharMetas(); atualizarAlertas(); aviso('Metas salvas.');
};

// ------------------------------------------------------------ alertas (0.1.3)
// calculados a cada desenho: posts indo muito bem ou muito mal, metas em risco, redes paradas, coleta atrasada
function calcularAlertas() {
  const r = [], agora = Date.now(), dia = 864e5;
  const redes = [['youtube', YT?.videos, v => v.views, v => v.titulo], ['facebook', META?.fb?.posts, alcanceDe, p => p.texto], ['instagram', META?.ig?.posts, alcanceDe, p => p.texto], ['tiktok', META?.tt?.posts, alcanceDe, p => p.texto]];
  for (const [rede, posts, valor, titulo] of redes) {
    if (!posts?.length) continue;
    const nomeR = rede === 'youtube' ? 'YouTube' : NOME_REDE[rede];
    const curtoT = p => { const t = (titulo(p) || '').replace(/\s+/g, ' ').trim(); return t ? '“' + (t.length > 60 ? t.slice(0, 60) + '…' : t) + '”' : '(sem texto)'; };
    const base = posts.filter(p => agora - new Date(p.publicado) <= 90 * dia && valor(p) != null);
    const medTipo = {}; for (const p of base) (medTipo[p.tipo] = medTipo[p.tipo] || []).push(valor(p));
    for (const k in medTipo) medTipo[k] = medTipo[k].length >= 5 ? mediana(medTipo[k]) : 0;
    const unid = rede === 'youtube' ? 'visualizações' : (ALC || 'alcance');
    for (const p of posts) {
      const idade = agora - new Date(p.publicado), v = valor(p), med = medTipo[p.tipo];
      if (v == null || !med) continue;
      if (idade >= dia && idade <= 7 * dia && v >= med * 2)
        r.push({ id: `top:${rede}:${p.id}`, tipo: 'bom', notificar: true, rede, post: p.id, texto: `🚀 ${nomeR}: ${esc(curtoT(p))} já tem ${num(v)} de ${unid} — ${(v / med).toLocaleString('pt-BR', { maximumFractionDigits: 1 })}× a mediana do tipo. Vale compartilhar de novo nos grupos.` });
      else if (idade >= 3 * dia && idade <= 7 * dia && med >= 50 && v <= med * 0.4)
        r.push({ id: `fraco:${rede}:${p.id}`, tipo: 'ruim', rede, post: p.id, texto: `📉 ${nomeR}: ${esc(curtoT(p))} ficou em ${num(v)} de ${unid} (${pct(v / med * 100)} da mediana do tipo). Vale rever horário, título e imagem nas próximas.` });
    }
    // rede parada
    const ult = Math.max(...posts.map(p => +new Date(p.publicado)));
    const limite = rede === 'youtube' ? 10 : 5, parado = Math.floor((agora - ult) / dia);
    if (parado >= limite) r.push({ id: `parado:${rede}:${ult}`, tipo: 'aviso', texto: `⏸ ${nomeR}: nenhuma publicação há ${parado} dias.` });
    // meta em risco (do dia 10 em diante)
    const metas = PREFS.metas?.[rede] || {}, rm = resultadoMes(rede);
    if (rm && new Date().getDate() >= 10) for (const [c, nome] of camposMeta(rede)) {
      if (!(metas[c] > 0) || rm[c] == null || rm[c] >= metas[c]) continue;
      const proj = ritmo(rm, c);
      if (proj != null && proj < metas[c] * 0.8)
        r.push({ id: `meta:${rede}:${c}:${new Date().getFullYear()}-${new Date().getMonth()}`, tipo: 'ruim', notificar: true, rede, texto: `🎯 ${nomeR}: no ritmo atual, ${nome.toLowerCase()} chega a ${num(proj)} no fim do mês — a meta é ${num(metas[c])}.` });
    }
    // coleta atrasada (o programa coleta sozinho a cada 6 h quando está aberto)
    const d = dadosRede(rede);
    if (d?.coletado && agora - new Date(d.coletado) > 26 * 3600e3)
      r.push({ id: `velho:${rede}:${new Date().toISOString().slice(0, 10)}`, tipo: 'aviso', texto: `⚠ ${nomeR}: os números são de ${haQuanto(d.coletado)}. Clique em Coletar agora (ou confira a conexão).` });
  }
  // comentários sem resposta nos últimos 3 dias (o id é o do mais novo, então um comentário novo volta a acender o sino)
  const p3 = pendentes(3).sort((a, b) => new Date(b.data) - new Date(a.data));
  if (p3.length) r.push({ id: `coment:${p3[0].id}`, tipo: 'aviso', aba: 'comentarios',
    texto: `💬 ${p3.length} ${p3.length === 1 ? 'comentário' : 'comentários'} sem resposta nos últimos 3 dias. Uma resposta rápida ajuda o post a alcançar mais.` });
  return r;
}
let ALERTAS = [];
function atualizarAlertas() {
  if (EST?.demo) return;
  ALERTAS = calcularAlertas();
  const vistos = new Set(PREFS.vistos || []);
  const novos = ALERTAS.filter(a => !vistos.has(a.id));
  $('#alertasN').hidden = !novos.length; $('#alertasN').textContent = novos.length;
  // aviso do Windows para o que é importante e ainda não foi avisado (um só balão, resumindo)
  const notif = new Set(PREFS.notificados || []);
  const avisar = ALERTAS.filter(a => a.notificar && !notif.has(a.id));
  if (avisar.length) {
    const tira = s => s.replace(/<[^>]+>/g, '').replace(/&quot;/g, '"').replace(/&amp;/g, '&').replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&#39;/g, "'");
    pedir('notificar', { titulo: avisar.length > 1 ? `Clara Mídias: ${avisar.length} alertas` : 'Clara Mídias', texto: avisar.slice(0, 2).map(a => tira(a.texto)).join('\n') }).catch(() => { });
    PREFS.notificados = [...notif, ...avisar.map(a => a.id)].slice(-300); salvarPrefs();
  }
  if (!$('#alertasPainel').hidden) desenharAlertas();
}
function desenharAlertas() {
  const vistos = new Set(PREFS.vistos || []);
  $('#alertasPainel').innerHTML = `<div class="bloco-topo"><h2>🔔 Alertas</h2><button type="button" data-fechar-alertas>✕</button></div>` +
    (ALERTAS.length ? ALERTAS.map(a => `<div class="alerta ${a.tipo}${vistos.has(a.id) ? '' : ' novo'}"${a.post ? ` data-rede="${a.rede}" data-post="${esc(a.post)}"` : ''}${a.aba ? ` data-ir-aba="${a.aba}"` : ''}>${a.texto}</div>`).join('')
      : '<p class="cinza">Nenhum alerta agora. Aqui aparecem posts indo muito bem ou muito mal, metas do mês em risco e redes paradas.</p>');
  $('#alertasPainel [data-fechar-alertas]').onclick = () => $('#alertasPainel').hidden = true;
  $$('#alertasPainel [data-ir-aba]').forEach(x => x.onclick = () => { $('#alertasPainel').hidden = true; irPara(x.dataset.irAba); });
  $$('#alertasPainel [data-post]').forEach(x => x.onclick = () => {
    $('#alertasPainel').hidden = true; irPara('painel');
    const b = $(`.rede[data-rede="${x.dataset.rede}"]`); if (b && REDE !== x.dataset.rede) b.click();
    if (x.dataset.rede === 'youtube') abrirDetalhe(x.dataset.post); else abrirDetalheMeta(x.dataset.post);
  });
}
$('#btnAlertas').onclick = () => {
  const p = $('#alertasPainel'); p.hidden = !p.hidden; if (p.hidden) return;
  desenharAlertas();
  PREFS.vistos = [...new Set([...(PREFS.vistos || []), ...ALERTAS.map(a => a.id)])].slice(-500); salvarPrefs();
  $('#alertasN').hidden = true;
};

// ------------------------------------------------------------ comentários e marcações (0.1.3)
let COMENT = { itens: [], avisos: [] };
const NOME_REDE3 = { youtube: 'YouTube', facebook: 'Facebook', instagram: 'Instagram', tiktok: 'TikTok' };
function resolvidos() { return new Set(PREFS.resolvidos || []); }
// "pendente" = comentário sem resposta da paróquia e não marcado como resolvido
function pendentes(dias = 30) {
  const res = resolvidos(), desde = Date.now() - dias * 864e5;
  return (COMENT.itens || []).filter(c => c.tipo === 'comentario' && c.respondido === false && !res.has(c.id) && new Date(c.data) >= desde);
}
function desenharComentarios() {
  const n7 = pendentes(7).length;
  $('#comentN').hidden = !n7; $('#comentN').textContent = n7;
  if ($('section[data-aba="comentarios"]').hidden) return;
  $('#cmLida').textContent = COMENT.lida ? 'lidos ' + haQuanto(COMENT.lida) : 'ainda não lidos';
  $('#cmAvisos').hidden = !(COMENT.avisos || []).length;
  $('#cmAvisos').innerHTML = (COMENT.avisos || []).map(a => '⚠ ' + esc(a)).join('<br>') +
    ((COMENT.avisos || []).some(a => a.startsWith('YouTube')) ? '<br><span class="dica">Para ler os comentários do YouTube, o Clara Mídias precisa de uma permissão a mais do Google: ela entra quando o YouTube for conectado de novo (Conexões).</span>' : '');
  const rede = $('#cmRede').value, tipo = $('#cmTipo').value, sem = $('#cmSem').checked, busca = $('#cmBusca').value.trim().toLowerCase();
  const res = resolvidos();
  const l = (COMENT.itens || []).filter(c => (!rede || c.rede === rede) && (!tipo || c.tipo === tipo)
    && (!sem || c.tipo !== 'comentario' || (c.respondido === false && !res.has(c.id)))
    && (!busca || (c.texto || '').toLowerCase().includes(busca) || (c.quem || '').toLowerCase().includes(busca)));
  // resumo por rede
  const pend = pendentes(30);
  $('#cmResumo').innerHTML = ['youtube', 'facebook', 'instagram'].map(r => {
    const todos = (COMENT.itens || []).filter(c => c.rede === r && c.tipo === 'comentario'); if (!todos.length) return '';
    const p = pend.filter(c => c.rede === r).length;
    return `<div class="card"><div class="rot">${NOME_REDE3[r]}</div><div class="num">${num(p)}</div><div class="var cinza">sem resposta, de ${num(todos.length)} comentários</div></div>`;
  }).join('');
  $('#cmLista').innerHTML = l.slice(0, 300).map(c => `<div class="cm ${c.tipo}${c.respondido === false && !res.has(c.id) ? ' pend' : ''}">
      <div class="cm-topo"><span class="bola ${c.rede === 'youtube' ? 'yt' : c.rede === 'facebook' ? 'fb' : 'ig'}"></span><b>${esc(c.quem || '')}</b>
        <span class="cinza">${c.tipo === 'marcacao' ? 'marcou a paróquia · ' : ''}${data(c.data)}</span>
        ${c.tipo === 'comentario' ? (c.respondido ? '<span class="selo-ok">respondido</span>' : res.has(c.id) ? '<span class="selo-ok">resolvido</span>' : '<span class="selo-pend">sem resposta</span>') : ''}</div>
      <div class="cm-texto">${esc(c.texto) || '<span class="cinza">(sem texto)</span>'}</div>
      ${c.postTitulo ? `<div class="dica">em: ${esc(c.postTitulo.length > 90 ? c.postTitulo.slice(0, 90) + '…' : c.postTitulo)}</div>` : ''}
      <div class="cm-botoes">${c.curtidas ? `<span class="cinza">♥ ${num(c.curtidas)}</span>` : ''}${c.respostas ? `<span class="cinza">💬 ${num(c.respostas)}</span>` : ''}
        <button type="button" data-url="${esc(c.link)}">Abrir ↗</button>
        ${c.tipo === 'comentario' && !c.respondido ? `<button type="button" data-resolver="${esc(c.id)}">${res.has(c.id) ? '↺ Voltar para pendente' : '✓ Marcar como resolvido'}</button>` : ''}</div>
    </div>`).join('') || '<p class="cinza" style="padding:16px 0">Nada neste filtro.' + (sem ? ' 🙌' : '') + '</p>';
  $$('#cmLista [data-url]').forEach(b => b.onclick = () => b.dataset.url && pedir('abrir', { url: b.dataset.url }));
  $$('#cmLista [data-resolver]').forEach(b => b.onclick = () => {
    const s = resolvidos(), id = b.dataset.resolver; if (s.has(id)) s.delete(id); else s.add(id);
    PREFS.resolvidos = [...s].slice(-2000); salvarPrefs(); desenharComentarios(); atualizarAlertas();
  });
}
['#cmRede', '#cmTipo', '#cmSem'].forEach(s => $(s).onchange = desenharComentarios);
$('#cmBusca').oninput = desenharComentarios;
$('#cmLer').onclick = async () => {
  try { COMENT = await trabalhar('Lendo os comentários…', () => pedir('comentariosLer')); desenharComentarios(); atualizarAlertas(); }
  catch (e) { aviso(e.message, true); }
};

function melhorDe(linhas, geral, minN = 2) {
  const ok = linhas.filter(l => l.n >= minN); if (ok.length < 2 || !geral) return null;
  const m = ok.reduce((a, b) => b.med > a.med ? b : a);
  return m.med >= geral * 1.25 ? m : null;
}

function desenharInteligencia() {
  desenharPublico($('#iRede').value);
  if ($('#iRede').value !== 'youtube') return desenharIntelMeta($('#iRede').value);
  $('#iVazio').innerHTML = '<p>Ainda não há publicações suficientes para comparar.</p>';
  const tem = !!(YT && YT.videos && YT.videos.length);
  const per = +$('#iPeriodo').value, desde = per ? Date.now() - per * 864e5 : 0;
  // só o que já teve tempo de juntar visualizações (mais de 3 dias) e é público
  const base = tem ? YT.videos.filter(v => new Date(v.publicado) >= desde && Date.now() - new Date(v.publicado) > 3 * 864e5 && (!v.privacidade || v.privacidade === 'public')) : [];
  $('#iVazio').hidden = base.length >= 5;
  $('#iSugestoes').hidden = $('#iTipos').hidden = base.length < 5;
  if (base.length < 5) return;

  const sug = [];
  let html = '';
  for (const tipo of ['live', 'video', 'short']) {
    const l = base.filter(v => v.tipo === tipo); if (l.length < 4) continue;
    const geral = mediana(l.map(v => v.views));
    const pctMed = media(l.filter(v => v.temAnalytics).map(v => v.aPctMedio));
    const porDia = grupos(l, v => DIAS[new Date(v.publicado).getDay()], DIAS);
    const porHora = grupos(l, v => faixa(new Date(v.publicado).getHours()), FAIXAS.map(f => f[0]));
    const blocosDur = tipo === 'short' ? [['até 20 s', 0, 20], ['21–40 s', 21, 40], ['41–60 s', 41, 60], ['mais de 60 s', 61, 1e9]]
      : tipo === 'live' ? [['até 45 min', 0, 2700], ['45–75 min', 2701, 4500], ['mais de 75 min', 4501, 1e9]]
      : [['até 3 min', 0, 180], ['3–8 min', 181, 480], ['8–15 min', 481, 900], ['mais de 15 min', 901, 1e9]];
    const porDur = grupos(l, v => (blocosDur.find(b => v.duracaoS >= b[1] && v.duracaoS <= b[2]) || [null])[0], blocosDur.map(b => b[0]));
    const porTit = grupos(l, v => v.titulo.length < 40 ? 'curto (< 40 letras)' : v.titulo.length <= 70 ? 'médio (40–70)' : 'longo (> 70)', ['curto (< 40 letras)', 'médio (40–70)', 'longo (> 70)']);
    const porDesc = grupos(l, v => v.tamDescricao < 100 ? 'quase sem descrição' : v.tamDescricao < 500 ? 'descrição média' : 'descrição longa', ['quase sem descrição', 'descrição média', 'descrição longa']);
    const porTempo = grupos(l, v => tempoLit(v.publicado), TEMPOS);
    const porFesta = grupos(l, v => festaPerto(v.publicado) ? 'festa ou véspera' : 'dias comuns', ['festa ou véspera', 'dias comuns']);
    sugLiturgia(sug, NOME_TIPOS[tipo].toLowerCase(), porTempo, porFesta, geral, 'tiveram mais visualizações');
    const porEv = AGENDA?.eventos?.length ? grupos(l, v => pertoEvento(v.publicado), EV_GRUPOS) : [];
    sugEventos(sug, NOME_TIPOS[tipo], porEv, geral, 'tiveram mais visualizações', tipo === 'live');
    const recentes = [...l].sort((a, b) => new Date(b.publicado) - new Date(a.publicado));
    const ult = mediana(recentes.slice(0, 8).map(v => v.views)), ant = mediana(recentes.slice(8, 16).map(v => v.views));

    const nome = NOME_TIPOS[tipo].toLowerCase();
    const d = melhorDe(porDia, geral); if (d && tipo !== 'live') sug.push(`<b>${NOME_TIPOS[tipo]}</b> publicados ${naDia(d.k)} tiveram mediana de ${curto(d.med)} visualizações — ${(d.med / geral).toLocaleString('pt-BR', { maximumFractionDigits: 1 })}× a mediana geral dos ${nome} (${curto(geral)}).`);
    const h = melhorDe(porHora, geral); if (h && tipo !== 'live') sug.push(`<b>${NOME_TIPOS[tipo]}</b> que saíram de <b>${h.k}</b> foram melhor: mediana de ${curto(h.med)} contra ${curto(geral)} no geral.`);
    const okDur = porDur.filter(x => x.n >= 2 && x.pct > 0);
    if (okDur.length >= 2) { const bd = okDur.reduce((a, b) => b.pct > a.pct ? b : a); sug.push(`${tipo === 'live' ? 'Nas lives, as' : `Nos ${nome}, os`} de <b>${bd.k}</b> foram ${tipo === 'live' ? 'as mais assistidas' : 'os mais assistidos'} até o fim (${pct(bd.pct)} em média).`); }
    const ds = melhorDe(porDesc, geral); if (ds && ds.k !== 'quase sem descrição') sug.push(`${NOME_TIPOS[tipo]} com <b>${ds.k}</b> tiveram mediana maior (${curto(ds.med)}): vale caprichar no texto e nos links.`);
    const osUlt = tipo === 'live' ? 'As últimas lives' : `Os últimos ${nome}`, dosAnt = tipo === 'live' ? 'das anteriores' : 'dos anteriores';
    if (ant && ult >= ant * 1.3) sug.push(`${osUlt} estão indo melhor: mediana de ${curto(ult)} contra ${curto(ant)} ${dosAnt}. 👏`);
    else if (ant && ult <= ant * 0.7) sug.push(`${osUlt} caíram: mediana de ${curto(ult)} contra ${curto(ant)} ${dosAnt} — vale rever horário, título e miniatura.`);

    html += `<div class="bloco tipo-intel"><h2><span class="selo ${tipo}">${NOME_TIPOS[tipo]}</span> ${l.length} publicações · mediana de ${curto(geral)} visualizações${pctMed ? ` · ${pct(pctMed)} assistido em média` : ''}</h2>
      <p class="dica">Barras = mediana de visualizações (entre parênteses, quantas publicações). A barra colorida é a melhor do grupo.</p>
      <div class="grade3">
        ${tipo !== 'live' ? miniGrafico('Dia da semana da publicação', porDia) : miniGrafico('Dia da semana da live', porDia)}
        ${miniGrafico(tipo === 'live' ? 'Horário de início' : 'Horário da publicação', porHora)}
        ${miniGrafico('Duração × % assistido em média', porDur, 'pct', pct)}
        ${miniGrafico('Tamanho do título', porTit)}
        ${miniGrafico('Descrição', porDesc)}
        ${miniGrafico('Tempo litúrgico', porTempo)}
        ${miniGrafico('Dias de festa', porFesta)}
        ${miniGrafico('Eventos da paróquia (agenda)', porEv)}
        ${miniArranque('youtube', l)}
      </div></div>`;
    sugArranque(sug, 'youtube', l, NOME_TIPOS[tipo]);
  }
  $('#iSugestoes').innerHTML = `<h2>💡 Sugestões para as próximas publicações</h2>` +
    (sug.length ? `<ul class="sugestoes">${sug.map(s => `<li>${s}</li>`).join('')}</ul>` : '<p class="cinza">Ainda não há diferenças fortes o bastante para sugerir mudanças (com mais publicações, os padrões aparecem).</p>') +
    `<p class="dica">Cálculos do Clara Mídias a partir dos números do YouTube; publicações dos últimos 3 dias ainda não entram.</p>`;
  $('#iTipos').innerHTML = html;
}
$('#iPeriodo').onchange = $('#iRede').onchange = desenharInteligencia;

// ------------------------------------------------------------ Facebook e Instagram
const TIPOS_META = { foto: 'Foto', video: 'Vídeo', reel: 'Reel', carrossel: 'Carrossel', texto: 'Texto', link: 'Link', live: 'Live', evento: 'Evento' };
const TIPOS_META_PL = { foto: 'Fotos', video: 'Vídeos', reel: 'Reels', carrossel: 'Carrosséis', texto: 'Textos', link: 'Links', live: 'Lives', evento: 'Eventos' };
const NOME_REDE = { facebook: 'Facebook', instagram: 'Instagram', tiktok: 'TikTok' };
const n0 = v => v == null ? null : v;
let ALC = 'alcance';
function palavraAlc(d) { return ALC = (d?.posts || []).some(p => p.alcance != null) ? 'alcance' : 'visualizações'; }
function alcanceDe(p) { return p.alcance ?? p.views ?? null; }
function interacoes(p) { return (p.curtidas || 0) + (p.comentarios || 0) + (p.compart || 0) + (p.salvos || 0); }
function taxa(p) { const a = alcanceDe(p); return a >= 20 ? interacoes(p) / a * 100 : null; }
const FEM = { foto: 1, live: 1 };
const pub = t => FEM[t] ? 'publicadas' : 'publicados';
const naDia = d => (d === 'sábado' || d === 'domingo' ? 'no ' : 'na ') + '<b>' + d + '</b>';
function numOu(v) { return v == null ? '—' : num(v); }

function desenharMeta() {
  desenharStories();
  const d = dadosRede(), rede = REDE, conectado = rede === 'tiktok' ? EST?.tt?.conectado : EST?.meta?.conectado;
  const tem = !!(d && d.conta && d.conta.id);
  $('#semDados').hidden = tem; $('#painelMeta').hidden = !tem;
  if (!tem) {
    $('#semDadosIco').textContent = rede === 'facebook' ? '📘' : rede === 'tiktok' ? '🎵' : '📸';
    $('#semDadosTit').textContent = 'Ainda não há números do ' + NOME_REDE[rede] + '.';
    $('#semDadosTxt').innerHTML = EST?.modo === 'cliente' ? 'Os números vêm do computador <b>Master</b> pela nuvem da paróquia: veja a aba <b>☁ Nuvem</b> e clique em <b>☁ Buscar números</b>.' : rede === 'instagram' && conectado && !EST.meta.temInstagram ? 'A Página conectada não tem conta do Instagram ligada a ela.'
      : conectado ? 'Clique em <b>Coletar agora</b> (no alto) para buscar os números.' : rede === 'tiktok' ? 'Conecte o TikTok na aba <b>Conexões</b>.' : 'Conecte o Facebook e o Instagram na aba <b>Conexões</b>.';
    return;
  }
  palavraAlc(d);
  $('#mTipoSub').textContent = 'mediana de ' + ALC + ' · últimos 90 dias';
  const c = d.conta;
  $('#mFoto').src = c.foto || 'icone.svg';
  $('#mNome').textContent = (rede === 'instagram' || (rede === 'tiktok' && c.usuario)) ? '@' + c.usuario : c.nome;
  $('#mSub').textContent = rede === 'tiktok' ? `${c.nome}${c.posts ? ' · ' + num(c.posts) + ' vídeos no perfil' : ''}${c.curtidas ? ' · ' + num(c.curtidas) + ' curtidas' : ''} · ${num(d.posts.length)} lidos` : rede === 'instagram' ? `${c.nome} · ${num(c.posts)} publicações no perfil · ${num(d.posts.length)} lidas (últimos 2 anos)` : `${num(d.posts.length)} publicações lidas (último ano)`;
  $('#mAvisos').hidden = !(d.avisos || []).length;
  $('#mAvisos').innerHTML = (d.avisos || []).map(a => '⚠ ' + esc(a)).join('<br>');

  // quadros
  const dias = d.dias || [];
  const soma = (lista, k) => lista.reduce((a, x) => a + (x[k] || 0), 0);
  const ult28 = dias.slice(-28), ant28 = dias.length >= 56 ? dias.slice(-56, -28) : null;
  const temAlc = dias.some(x => x.alcance != null), temViews = dias.some(x => x.views != null);   // (0.1.3) as duas medidas
  const recentes = d.posts.filter(p => Date.now() - new Date(p.publicado) <= 28 * 864e5);
  const medAlc = mediana(recentes.map(alcanceDe).filter(v => v != null));
  const ganhos = dias.some(x => x.seguidores != null) ? soma(ult28, 'seguidores') : null;
  $('#mCards').innerHTML = [
    ['Seguidores', curto(c.seguidores), ganhos != null ? `<span class="sobe">+${num(ganhos)}</span> <span class="cinza">nos últimos 28 dias</span>` : (rede === 'facebook' && c.curtidas ? `<span class="cinza">${num(c.curtidas)} curtidas na Página</span>` : '')],
    ['Visualizações (28 dias)', temViews ? curto(soma(ult28, 'views')) : '—', temViews && ant28 ? variacao(soma(ult28, 'views'), soma(ant28, 'views')) : '<span class="cinza">vezes que o conteúdo foi visto</span>'],
    ['Alcance por dia (soma de 28 dias)', temAlc ? curto(soma(ult28, 'alcance')) : '—', temAlc && ant28 ? variacao(soma(ult28, 'alcance'), soma(ant28, 'alcance')) : '<span class="cinza">contas alcançadas, somadas dia a dia</span>'],
    ['Publicações (28 dias)', num(recentes.length), recentes.length ? `<span class="cinza">mediana de ${curto(medAlc)} de ${ALC}</span>` : ''],
    ['Interações (28 dias)', curto(recentes.reduce((a, p) => a + interacoes(p), 0)), '<span class="cinza">curtidas, comentários, compart. e salvos</span>'],
  ].map(([r, n, v]) => `<div class="card"><div class="rot">${r}</div><div class="num">${n}</div><div class="var">${v}</div></div>`).join('');

  // gráfico dia a dia (alcance; se não houver, visualizações)
  const campo = temViews ? 'views' : 'alcance';   // (0.1.3) visualizações primeiro: a medida comum às três redes
  $('#mGrafTit').textContent = (campo === 'alcance' ? 'Alcance' : 'Visualizações') + ' por dia';
  grafDiasEm($('#mGrafDias'), dias.filter(x => x[campo] != null).map(x => ({ dia: x.dia, views: x[campo] })), campo === 'alcance' ? 'contas alcançadas' : 'visualizações');
  // (25/12/2026) o TikTok não informa números dia a dia nem marcações: só os de cada vídeo
  if (rede === 'tiktok' && !temViews && !temAlc) $('#mGrafDias').innerHTML = '<p class="cinza">O TikTok não informa os números dia a dia; veja os de cada vídeo na tabela abaixo.</p>';
  $('#mMarcBloco').hidden = rede === 'tiktok';

  // por tipo
  const base90 = d.posts.filter(p => Date.now() - new Date(p.publicado) <= 90 * 864e5 && alcanceDe(p) != null);
  const porTipo = {};
  base90.forEach(p => (porTipo[p.tipo] = porTipo[p.tipo] || []).push(p));
  const linhas = Object.entries(porTipo).map(([t, l]) => ({ t, n: l.length, med: mediana(l.map(alcanceDe)), tx: media(l.map(taxa).filter(v => v != null)) })).sort((a, b) => b.med - a.med);
  const maxT = Math.max(1, ...linhas.map(l => l.med));
  $('#mPorTipo').innerHTML = linhas.length ? linhas.map(l => `<div class="tipo-linha"><span>${TIPOS_META_PL[l.t] || l.t}</span><div class="tipo-barra" style="width:${Math.max(2, l.med / maxT * 100)}%"></div><span class="n">${curto(l.med)}</span></div>
      <div class="dica" style="margin:-6px 0 8px 88px">${l.n} publicações · engajamento ${l.tx.toLocaleString('pt-BR', { maximumFractionDigits: 1 })}%</div>`).join('')
    : '<p class="cinza">Sem métricas de alcance nos últimos 90 dias.</p>';

  // filtro de tipos
  const sel = $('#mfTipo'), atual = sel.value;
  const tipos = [...new Set(d.posts.map(p => p.tipo))];
  sel.innerHTML = '<option value="">Todos os tipos</option>' + tipos.map(t => `<option value="${t}">${TIPOS_META_PL[t] || t}</option>`).join('');
  sel.value = tipos.includes(atual) ? atual : '';
  desenharTabelaMeta();

  // marcações
  const marc = d.marcacoes || [];
  $('#mMarcSub').textContent = rede === 'instagram' ? 'publicações em que marcaram @' + c.usuario : 'publicações que marcaram a Página';
  $('#mMarc').innerHTML = marc.length ? `<table class="tabela"><tbody>${marc.slice(0, 50).map(m => `<tr data-url="${esc(m.link)}">
      <td>${esc(m.quem)}</td><td class="tit">${esc(m.texto) || '<span class="cinza">(sem texto)</span>'}</td><td>${data(m.data)}</td>
      <td class="n">${m.curtidas != null ? '♥ ' + num(m.curtidas) : ''}</td><td class="n">${m.comentarios != null ? '💬 ' + num(m.comentarios) : ''}</td></tr>`).join('')}</tbody></table>`
    : '<p class="cinza">Nenhuma marcação encontrada (ou a Meta não informou).</p>';
  $$('#mMarc tr[data-url]').forEach(tr => tr.onclick = () => tr.dataset.url && pedir('abrir', { url: tr.dataset.url }));
}

// gráfico de barras por dia (reaproveitado do YouTube)
function grafDiasEm(el, dias, unidade) {
  if (!dias.length) { el.innerHTML = '<p class="cinza">A Meta ainda não informou os números dia a dia.</p>'; return; }
  const W = 900, H = 220, m = { l: 44, r: 8, t: 10, b: 22 };
  const max = Math.max(1, ...dias.map(d => d.views));
  const bw = (W - m.l - m.r) / dias.length;
  const y = v => H - m.b - v / max * (H - m.t - m.b);
  let s = `<svg viewBox="0 0 ${W} ${H}" preserveAspectRatio="none">`;
  for (const f of [0, .5, 1]) s += `<text x="${m.l - 6}" y="${y(max * f) + 4}" text-anchor="end">${curto(max * f)}</text>`;
  dias.forEach((d, i) => {
    const dt = new Date(d.dia + 'T12:00');
    s += `<rect class="barra${dt.getDay() === 0 ? ' dom' : ''}" x="${m.l + i * bw + .5}" y="${y(d.views)}" width="${Math.max(1, bw - 1)}" height="${H - m.b - y(d.views)}"><title>${dt.toLocaleDateString('pt-BR')} (${DIAS3[dt.getDay()]}): ${num(d.views)} ${unidade}</title></rect>`;
    if (dt.getDate() === 1) s += `<text x="${m.l + i * bw}" y="${H - 6}">${dt.toLocaleDateString('pt-BR', { month: 'short' })}</text>`;
  });
  const pts = [];
  dias.forEach((d, i) => { if (i >= 6) pts.push(`${m.l + i * bw + bw / 2},${y(media(dias.slice(i - 6, i + 1).map(x => x.views)))}`); });
  if (pts.length) s += `<polyline class="linha" points="${pts.join(' ')}"/>`;
  el.innerHTML = s + '</svg><p class="dica">Barras mais claras = domingos.</p>';
}

function desenharTabelaMeta() {
  const d = dadosRede(); if (!d) return;
  const tipo = $('#mfTipo').value, per = +$('#mfPeriodo').value, busca = $('#mfBusca').value.trim().toLowerCase();
  const desde = per ? Date.now() - per * 864e5 : 0;
  const l = d.posts.filter(p => (!tipo || p.tipo === tipo) && new Date(p.publicado) >= desde && (!busca || (p.texto || '').toLowerCase().includes(busca)));
  const k = MORD.campo, s = MORD.asc ? 1 : -1;
  const val = p => k === 'taxa' ? taxa(p) : k === 'alcance' ? alcanceDe(p) : p[k];
  l.sort((a, b) => (k === 'texto' || k === 'tipo') ? s * String(a[k] || '').localeCompare(String(b[k] || '')) : k === 'publicado' ? s * (new Date(a.publicado) - new Date(b.publicado)) : s * ((val(a) ?? -1) - (val(b) ?? -1)));
  $$('#mTabela th').forEach(th => { th.classList.toggle('ord', th.dataset.ord === k); th.classList.toggle('asc', th.dataset.ord === k && MORD.asc); });
  $('#mTabela tbody').innerHTML = l.map(p => { const tx = taxa(p); return `<tr data-id="${esc(p.id)}">
    <td>${p.miniatura ? `<img src="${esc(p.miniatura)}" alt="" loading="lazy" referrerpolicy="no-referrer" onerror="this.style.visibility='hidden'">` : ''}</td>
    <td class="tit">${esc(p.texto) || '<span class="cinza">(sem texto)</span>'}</td>
    <td><span class="selo m-${p.tipo}">${TIPOS_META[p.tipo] || p.tipo}</span></td>
    <td>${data(p.publicado)}</td>
    <td class="n">${numOu(p.alcance)}</td><td class="n">${numOu(p.views)}</td>
    <td class="n">${numOu(p.curtidas)}</td><td class="n">${numOu(p.comentarios)}</td><td class="n">${numOu(p.compart)}</td><td class="n">${numOu(p.salvos)}</td>
    <td class="n">${tx == null ? '—' : tx.toLocaleString('pt-BR', { maximumFractionDigits: 1 }) + '%'}</td></tr>`; }).join('')
    || '<tr><td colspan="11" class="cinza" style="text-align:center;padding:20px">Nenhuma publicação neste filtro.</td></tr>';
}
$$('#mTabela th[data-ord]').forEach(th => th.onclick = () => {
  MORD = { campo: th.dataset.ord, asc: MORD.campo === th.dataset.ord ? !MORD.asc : (th.dataset.ord === 'texto' || th.dataset.ord === 'tipo') };
  desenharTabelaMeta();
});
['#mfTipo', '#mfPeriodo'].forEach(s => $(s).onchange = desenharTabelaMeta);
$('#mfBusca').oninput = desenharTabelaMeta;
$('#mTabela tbody').onclick = e => { const tr = e.target.closest('tr[data-id]'); if (tr) abrirDetalheMeta(tr.dataset.id); };

async function abrirDetalheMeta(id) {
  const d = dadosRede(), rede = REDE; const p = d?.posts.find(x => x.id === id); if (!p) return;
  const irmaos = d.posts.filter(x => x.tipo === p.tipo && alcanceDe(x) != null);
  const med = mediana(irmaos.map(alcanceDe)); const a = alcanceDe(p);
  const rel = med && a != null ? a / med : 0; palavraAlc(d);
  const tx = taxa(p);
  const linha = (rot, v) => `<div>${rot}<b>${v}</b></div>`;
  $('#detalheCorpo').innerHTML = `
    <div class="det-topo">${p.miniatura ? `<img src="${esc(p.miniatura)}" alt="" referrerpolicy="no-referrer">` : ''}
      <div><h2>${esc(p.texto) || '(sem texto)'}</h2>
        <p class="cinza"><span class="selo m-${p.tipo}">${TIPOS_META[p.tipo] || p.tipo}</span> · ${NOME_REDE[rede]} · ${data(p.publicado)} · ${num(p.hashtags)} hashtags · ${num(p.tamTexto)} letras</p>
        <p>${rel ? `${rel >= 1 ? '<span class="sobe">' : '<span class="desce">'}${rel.toLocaleString('pt-BR', { maximumFractionDigits: 1 })}×</span> a mediana de ${ALC} ${TIPOS_META_PL[p.tipo] ? 'dos(as) ' + TIPOS_META_PL[p.tipo].toLowerCase() : ''} (${num(med)}) <span class="dica">— cálculo do Clara Mídias</span>` : ''}</p>
        <div class="botoes"><button type="button" data-url="${esc(p.link)}">Abrir no ${NOME_REDE[rede]} ↗</button></div>
      </div></div>
    <div class="det-num">
      ${linha('Alcance', numOu(p.alcance))}${linha('Visualizações', numOu(p.views))}
      ${linha('Curtidas / reações', numOu(p.curtidas))}${linha('Comentários', numOu(p.comentarios))}
      ${linha('Compartilhamentos', numOu(p.compart))}${linha('Salvos', numOu(p.salvos))}
      ${linha('Engajamento', tx == null ? '—' : tx.toLocaleString('pt-BR', { maximumFractionDigits: 1 }) + '%')}
      ${p.cliques != null ? linha('Cliques', num(p.cliques)) : ''}${p.seguiram != null ? linha('Começaram a seguir', num(p.seguiram)) : ''}
      ${p.visitasPerfil != null ? linha('Visitas ao perfil', num(p.visitasPerfil)) : ''}${p.tempoMedioS != null ? linha('Tempo médio assistido', dur(p.tempoMedioS)) : ''}
    </div>
    ${htmlArranque(rede, p, irmaos, ALC)}
    <h3>${ALC === 'alcance' ? 'Alcance' : 'Visualizações'} a cada coleta</h3><div id="detCurva" class="graf"><p class="cinza">carregando…</p></div>`;
  $$('#detalheCorpo [data-url]').forEach(b => b.onclick = () => b.dataset.url && pedir('abrir', { url: b.dataset.url }));
  $('#detalhe').hidden = false;
  try { desenharCurva(await pedir('curvaMeta', { rede, id })); } catch (e) { $('#detCurva').innerHTML = `<p class="cinza">${esc(e.message)}</p>`; }
}
function desenharCurva(c) {
  const el = $('#detCurva');
  if (c.length < 2) { el.innerHTML = '<p class="cinza">A curva aparece depois de algumas coletas (o programa coleta sozinho a cada 6 horas enquanto está aberto).</p>'; return; }
  const W = 860, H = 180, m = { l: 50, r: 10, t: 10, b: 22 };
  const t0 = new Date(c[0].t), t1 = new Date(c[c.length - 1].t), max = Math.max(1, ...c.map(p => p.v));
  const x = t => m.l + (new Date(t) - t0) / Math.max(1, t1 - t0) * (W - m.l - m.r), y = v => H - m.b - v / max * (H - m.t - m.b);
  el.innerHTML = `<svg viewBox="0 0 ${W} ${H}" preserveAspectRatio="none" style="height:180px">
    <text x="${m.l - 6}" y="${y(max) + 4}" text-anchor="end">${curto(max)}</text><text x="${m.l - 6}" y="${y(0)}" text-anchor="end">0</text>
    <polyline class="linha" points="${c.map(p => `${x(p.t)},${y(p.v)}`).join(' ')}"/>
    <text x="${m.l}" y="${H - 4}">${t0.toLocaleDateString('pt-BR')}</text><text x="${W - m.r}" y="${H - 4}" text-anchor="end">${t1.toLocaleDateString('pt-BR')}</text></svg>`;
}

// inteligência do Facebook e do Instagram (cálculos do Clara Mídias, sobre o alcance)
function desenharIntelMeta(rede) {
  const d = dadosRede(rede);
  const per = +$('#iPeriodo').value, desde = per ? Date.now() - per * 864e5 : 0;
  const base = (d?.posts || []).filter(p => new Date(p.publicado) >= desde && Date.now() - new Date(p.publicado) > 2 * 864e5 && alcanceDe(p) != null)
    .map(p => ({ ...p, views: alcanceDe(p), tx: taxa(p) }));
  $('#iVazio').hidden = base.length >= 5;
  $('#iSugestoes').hidden = $('#iTipos').hidden = base.length < 5;
  if (base.length < 5) { $('#iVazio').innerHTML = `<p>${d ? 'Ainda não há publicações com alcance suficientes para comparar.' : 'Ainda não há números do ' + NOME_REDE[rede] + ' (conecte em Conexões e colete).'}</p>`; return; }

  palavraAlc(d);
  const sug = []; let html = '';
  const gruposTx = (lista, chave, ordem) => {
    const g = new Map();
    for (const v of lista) { const k = chave(v); if (k == null) continue; if (!g.has(k)) g.set(k, []); g.get(k).push(v); }
    const r = [...g.entries()].map(([k, vs]) => ({ k, n: vs.length, med: mediana(vs.map(v => v.views)), pct: media(vs.map(v => v.tx).filter(x => x != null)) }));
    if (ordem) r.sort((a, b) => ordem.indexOf(a.k) - ordem.indexOf(b.k));
    return r;
  };
  // comparação entre tipos
  const porTipo = gruposTx(base, p => TIPOS_META_PL[p.tipo] || p.tipo);
  const geralTudo = mediana(base.map(p => p.views));
  const mt = melhorDe(porTipo, geralTudo); if (mt) sug.push(`No ${NOME_REDE[rede]}, <b>${mt.k.toLowerCase()}</b> tiveram a maior mediana de ${ALC} (${curto(mt.med)}, ${(mt.med / geralTudo).toLocaleString('pt-BR', { maximumFractionDigits: 1 })}× a mediana geral).`);
  html += `<div class="bloco tipo-intel"><h2>${NOME_REDE[rede]}: ${base.length} publicações · mediana de ${curto(geralTudo)} ${ALC === 'alcance' ? 'de alcance' : 'visualizações'}</h2>
    <p class="dica">Barras = mediana de ${ALC} (entre parênteses, quantas publicações). A barra colorida é a melhor do grupo.</p>
    <div class="grade3">${miniGrafico('Tipo de publicação', porTipo)}${miniGrafico('Engajamento por tipo (interações ÷ alcance)', porTipo, 'pct', v => v.toLocaleString('pt-BR', { maximumFractionDigits: 1 }) + '%')}</div></div>`;

  const tipos = [...new Set(base.map(p => p.tipo))];
  for (const tipo of tipos) {
    const l = base.filter(p => p.tipo === tipo); if (l.length < 4) continue;
    const nome = (TIPOS_META_PL[tipo] || tipo);
    const geral = mediana(l.map(v => v.views));
    const porDia = gruposTx(l, v => DIAS[new Date(v.publicado).getDay()], DIAS);
    const porHora = gruposTx(l, v => faixa(new Date(v.publicado).getHours()), FAIXAS.map(f => f[0]));
    const porTexto = gruposTx(l, v => v.tamTexto < 80 ? 'curto (< 80 letras)' : v.tamTexto <= 300 ? 'médio (80–300)' : 'longo (> 300)', ['curto (< 80 letras)', 'médio (80–300)', 'longo (> 300)']);
    const porHash = gruposTx(l, v => v.hashtags === 0 ? 'sem hashtag' : v.hashtags <= 5 ? '1 a 5 hashtags' : 'mais de 5', ['sem hashtag', '1 a 5 hashtags', 'mais de 5']);
    const d1 = melhorDe(porDia, geral); if (d1) sug.push(`<b>${nome}</b> ${pub(tipo)} ${naDia(d1.k)} alcançaram mais: mediana de ${curto(d1.med)} contra ${curto(geral)} no geral.`);
    const h1 = melhorDe(porHora, geral); if (h1) sug.push(`<b>${nome}</b> que saíram de <b>${h1.k}</b> foram ${FEM[tipo] ? 'melhores' : 'melhores'}: mediana de ${curto(h1.med)} contra ${curto(geral)}.`);
    const t1 = melhorDe(porTexto, geral); if (t1) sug.push(`<b>${nome}</b> com texto <b>${t1.k.split(' (')[0]}</b> tiveram mais ${ALC} (mediana ${curto(t1.med)}).`);
    const x1 = melhorDe(porHash, geral); if (x1) sug.push(`<b>${nome}</b> ${x1.k === 'sem hashtag' ? '' : 'com '}<b>${x1.k}</b> alcançaram mais (mediana ${curto(x1.med)}).`);
    const porTempo = gruposTx(l, v => tempoLit(v.publicado), TEMPOS);
    const porFesta = gruposTx(l, v => festaPerto(v.publicado) ? 'festa ou véspera' : 'dias comuns', ['festa ou véspera', 'dias comuns']);
    sugLiturgia(sug, nome.toLowerCase(), porTempo, porFesta, geral, ALC === 'alcance' ? 'alcançaram mais' : 'tiveram mais visualizações');
    const porEv = AGENDA?.eventos?.length ? gruposTx(l, v => pertoEvento(v.publicado), EV_GRUPOS) : [];
    sugEventos(sug, nome, porEv, geral, ALC === 'alcance' ? 'alcançaram mais' : 'tiveram mais visualizações', !!FEM[tipo]);
    const rec = [...l].sort((a, b) => new Date(b.publicado) - new Date(a.publicado));
    const ult = mediana(rec.slice(0, 8).map(v => v.views)), ant = mediana(rec.slice(8, 16).map(v => v.views));
    if (ant && ult >= ant * 1.3) sug.push(`As últimas publicações de ${nome.toLowerCase()} estão alcançando mais: mediana de ${curto(ult)} contra ${curto(ant)} das anteriores. 👏`);
    else if (ant && ult <= ant * 0.7) sug.push(`As últimas publicações de ${nome.toLowerCase()} alcançaram menos: mediana de ${curto(ult)} contra ${curto(ant)} das anteriores — vale rever horário, texto e imagem.`);
    html += `<div class="bloco tipo-intel"><h2><span class="selo m-${tipo}">${nome}</span> ${l.length} publicações · mediana de ${curto(geral)} ${ALC === 'alcance' ? 'de alcance' : 'visualizações'}</h2>
      <div class="grade3">${miniGrafico('Dia da semana', porDia)}${miniGrafico('Horário', porHora)}${miniGrafico('Tamanho do texto', porTexto)}${miniGrafico('Hashtags', porHash)}${miniGrafico('Tempo litúrgico', porTempo)}${miniGrafico('Dias de festa', porFesta)}${miniGrafico('Eventos da paróquia (agenda)', porEv)}${miniArranque(rede, l)}</div></div>`;
    sugArranque(sug, rede, l, nome);
  }
  $('#iSugestoes').innerHTML = `<h2>💡 Sugestões para as próximas publicações no ${NOME_REDE[rede]}</h2>` +
    (sug.length ? `<ul class="sugestoes">${sug.map(s => `<li>${s}</li>`).join('')}</ul>` : '<p class="cinza">Ainda não há diferenças fortes o bastante para sugerir mudanças.</p>') +
    `<p class="dica">Cálculos do Clara Mídias a partir dos números da Meta (alcance = contas diferentes que viram); publicações dos últimos 2 dias ainda não entram.</p>`;
  $('#iTipos').innerHTML = html;
}

// ------------------------------------------------------------ público (quem acompanha) e Stories
let STORIES = [];
async function lerStories() {
  if (!EST?.meta?.conectado || !EST?.meta?.temInstagram) return;
  try { STORIES = await pedir('storiesColetar'); if (REDE === 'instagram') desenharStories(); } catch (e) { /* tenta de novo na próxima volta */ }
}
function desenharStories() {
  const b = $('#mStoriesBloco'); b.hidden = REDE !== 'instagram' || !STORIES.length;
  if (b.hidden) return;
  $('#mStoriesSub').textContent = `${STORIES.length} guardados · mediana de alcance ${curto(mediana(STORIES.map(s => s.alcance || 0)))}`;
  $('#mStories tbody').innerHTML = STORIES.slice(0, 60).map(s => `<tr data-url="${esc(s.link)}">
    <td>${s.miniatura ? `<img class="mini" src="${esc(s.miniatura)}" alt="" onerror="this.remove()">` : ''}</td><td>${data(s.publicado)}</td><td><span class="selo m-${s.tipo === 'video' ? 'reel' : 'foto'}">${s.tipo === 'video' ? 'Vídeo' : 'Foto'}</span></td>
    <td class="n">${numOu(s.alcance)}</td><td class="n">${numOu(s.views)}</td><td class="n">${numOu(s.respostas)}</td><td class="n">${numOu(s.compart)}</td>
    <td class="n">${numOu(s.avancos)}</td><td class="n">${numOu(s.voltas)}</td><td class="n">${numOu(s.saidas)}</td><td class="n">${numOu(s.pulos)}</td></tr>`).join('');
  $$('#mStories tbody tr').forEach(tr => tr.onclick = () => tr.dataset.url && pedir('abrir', { url: tr.dataset.url }));
}

function barrasFatias(titulo, fatias, fmt, max = 8) {
  const l = (fatias || []).filter(f => f.valor > 0).slice(0, max); if (!l.length) return '';
  const tot = l.reduce((a, f) => a + f.valor, 0), top = Math.max(...l.map(f => f.valor));
  return `<div class="mini"><h3>${titulo}</h3>${l.map(f => `<div class="lin"><span>${esc(f.nome.replace(/, [^,]*\(state\)$/, '').replace(/ \(state\)$/, ''))}</span>
    <div class="tr${f.valor === top ? ' melhor' : ''}" style="width:${Math.max(3, f.valor / top * 100)}%"></div><span class="n">${fmt ? fmt(f.valor, tot) : Math.round(f.valor / tot * 100) + '%'}</span></div>`).join('')}</div>`;
}
function graficoHoras(v) {
  const W = 1400, H = 180, m = { l: 8, r: 8, t: 8, b: 30 }, max = Math.max(1, ...v), bw = (W - m.l - m.r) / 24;
  let s = `<svg viewBox="0 0 ${W} ${H}" style="width:100%;height:auto;max-height:190px">`;
  v.forEach((x, h) => {
    const alt = x / max * (H - m.t - m.b);
    s += `<rect x="${m.l + h * bw + 2}" y="${H - m.b - alt}" width="${bw - 4}" height="${alt}" rx="2" fill="${x >= max * 0.95 ? '#3b82c4' : '#9cc3e6'}"><title>${h}h: ${num(x)} seguidores online (média)</title></rect>`;
    if (h % 3 === 0) s += `<text x="${m.l + h * bw + bw / 2}" y="${H - 5}" text-anchor="middle" font-size="19" fill="#8a94a6">${h}h</text>`;
  });
  return s + '</svg>';
}
function melhorJanela(v, tam = 3) {
  let b = 0, bi = 0;
  for (let i = 0; i < 24; i++) { let s = 0; for (let k = 0; k < tam; k++) s += v[(i + k) % 24]; if (s > b) { b = s; bi = i; } }
  return bi;
}
function desenharPublico(rede) {
  const el = $('#iPublico');
  const p = rede === 'youtube' ? YT?.publico : rede === 'instagram' ? META?.ig?.publico : null;
  if (rede === 'facebook') { el.innerHTML = '<div class="bloco"><h2>👥 Público</h2><p class="cinza">A Meta não mostra mais idade, gênero e cidade do público de Páginas do Facebook pela API. O público do Instagram (logo abaixo, escolhendo a rede) é praticamente o mesmo da paróquia.</p></div>'; return; }
  if (!p) { el.innerHTML = ''; return; }
  const dicas = []; let blocos = '';
  const pctF = (v, t) => Math.round(v / t * 100) + '%';
  if (rede === 'instagram') {
    if (p.onlinePorHora?.length === 24) {
      const v = p.onlinePorHora, i = melhorJanela(v), pico = v.indexOf(Math.max(...v)), antes = (i + 23) % 24;
      dicas.push(`Os seguidores do Instagram estão mais online entre <b>${i}h e ${(i + 3) % 24}h</b> (pico às ${pico}h). Publicar perto de <b>${antes}h–${i}h</b> ajuda o post a já estar no topo quando eles abrem o app.`);
      blocos += `<div class="mini largo"><h3>Seguidores online por hora (média dos últimos 30 dias, horário de Brasília)</h3>${graficoHoras(v)}</div>`;
    }
    blocos += barrasFatias('Idade', p.idade, pctF, 8) + barrasFatias('Gênero', p.genero, pctF) + barrasFatias('Cidades', p.cidades, pctF, 8);
  } else {
    const tv = (p.aparelhos || []).find(a => a.nome === 'TV'), totA = (p.aparelhos || []).reduce((a, f) => a + f.valor, 0);
    if (tv && totA && tv.valor / totA >= 0.25) dicas.push(`<b>${Math.round(tv.valor / totA * 100)}%</b> das horas assistidas no YouTube são pela <b>TV</b>: letreiros grandes, áudio limpo e começar a missa no horário fazem diferença.`);
    const ext = (p.origem || []).find(o => o.nome.startsWith('Links de fora')), totO = (p.origem || []).reduce((a, f) => a + f.valor, 0);
    if (ext && totO) dicas.push(`Links compartilhados fora do YouTube (WhatsApp, sites) trouxeram <b>${Math.round(ext.valor / totO * 100)}%</b> das visualizações dos últimos 28 dias${ext.valor / totO < 0.15 ? ' — mandar o link da live nos grupos da paróquia pode aumentar isso' : ''}.`);
    const busca = (p.origem || []).find(o => o.nome === 'Busca do YouTube');
    if (busca && totO && busca.valor / totO >= 0.2) dicas.push(`A <b>busca do YouTube</b> trouxe ${Math.round(busca.valor / totO * 100)}% das visualizações: títulos com "Santa Missa", a data e o nome da paróquia ajudam a ser encontrado.`);
    blocos += barrasFatias('De onde vieram as visualizações (28 dias)', p.origem, pctF, 8) + barrasFatias('Horas assistidas por aparelho (28 dias)', p.aparelhos, pctF)
      + barrasFatias('Idade (90 dias)', p.idade, (v) => Math.round(v) + '%') + barrasFatias('Gênero (90 dias)', p.genero, (v) => Math.round(v) + '%') + barrasFatias('Cidades (visualizações, 90 dias)', p.cidades, pctF, 8);
  }
  el.innerHTML = `<div class="bloco tipo-intel"><h2>👥 Público do ${rede === 'youtube' ? 'YouTube' : 'Instagram'}</h2>
    ${dicas.length ? `<ul class="sugestoes">${dicas.map(d => `<li>${d}</li>`).join('')}</ul>` : ''}
    <div class="grade3">${blocos}</div>
    <p class="dica">${rede === 'youtube' ? 'Idade e gênero contam só quem assiste logado e permite (o YouTube não mostra o resto).' : 'Idade, gênero e cidade são dos seguidores (a Meta só mostra com mais de 100).'} Atualizado na última coleta${p.atualizado ? ' (' + haQuanto(p.atualizado) + ')' : ''}.${p.aviso ? ' ⚠ ' + esc(p.aviso) : ''}</p></div>`;
}
// ------------------------------------------------------------ agenda da paróquia (eventos da Secretaria)
let AGENDA = null, MAPA_EV = null;
const isoDia = d => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
function desenharAgenda() {
  const a = EST?.agenda || {}, st = $('#agStatus');
  if (!a.fonte) { st.textContent = '○ A Secretaria deste computador não está conectada ao Google Drive'; st.className = 'status falta'; }
  else if (AGENDA) { st.textContent = `● ${AGENDA.eventos.length} eventos, lidos da nuvem da ${AGENDA.fonte} ${haQuanto(AGENDA.lida)}`; st.className = 'status ok'; }
  else { st.textContent = `○ Pronta para ler pela conexão da ${a.fonte}`; st.className = 'status falta'; }
  $('#agLer').disabled = !a.fonte;
  const hoje = isoDia(new Date());
  const prox = (AGENDA?.eventos || []).filter(e => (e.dataFim || e.data) >= hoje).slice(0, 6);
  $('#agProximos').innerHTML = prox.length ? `<p class="dica" style="margin-top:10px">Próximos: ${prox.map(e => `<b>${esc(e.titulo)}</b> (${new Date(e.data + 'T12:00').toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit' })})`).join(' · ')}</p>` : '';
}
$('#agLer').onclick = async () => {
  try { AGENDA = await trabalhar('Lendo a agenda da Secretaria…', () => pedir('agendaLer')); MAPA_EV = null; EST = await pedir('estado'); desenharAgenda(); aviso(`Agenda lida: ${AGENDA.eventos.length} eventos.`); }
  catch (e) { aviso(e.message, true); }
};
const EV_GRUPOS = ['até 7 dias antes', 'no dia do evento', 'outros dias'];
function pertoEvento(quando) {
  if (!AGENDA?.eventos?.length) return null;
  if (!MAPA_EV) {
    MAPA_EV = new Map();
    for (const e of AGENDA.eventos) {
      const ini = new Date(e.data + 'T12:00'), fim = new Date((e.dataFim || e.data) + 'T12:00');
      if ((fim - ini) / 864e5 > 14) continue;   // campanhas e coisas de semanas inteiras não contam
      for (let d = new Date(ini); d <= fim; d.setDate(d.getDate() + 1)) MAPA_EV.set(isoDia(d), 'no dia do evento');
      for (let k = 1; k <= 7; k++) { const d = new Date(ini); d.setDate(d.getDate() - k); const s = isoDia(d); if (!MAPA_EV.has(s)) MAPA_EV.set(s, 'até 7 dias antes'); }
    }
  }
  return MAPA_EV.get(isoDia(new Date(quando))) || 'outros dias';
}
function sugEventos(sug, nome, porEv, geral, verbo, fem) {
  const pb = fem ? 'publicadas' : 'publicados';
  const a = porEv.find(g => g.k === 'até 7 dias antes'), n = porEv.find(g => g.k === 'no dia do evento');
  if (a && a.n >= 3 && geral && a.med >= geral * 1.25) sug.push(`<b>${nome}</b> ${pb} na semana antes de um evento da paróquia ${verbo}: mediana de ${curto(a.med)} contra ${curto(geral)} — divulgar com antecedência funciona.`);
  if (n && n.n >= 3 && geral && n.med >= geral * 1.25) sug.push(`<b>${nome}</b> ${pb} no dia de um evento da paróquia ${verbo}: mediana de ${curto(n.med)} contra ${curto(geral)}.`);
}
comecar();
