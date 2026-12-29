// Clara Mídias — 📤 Publicações (0.1.9): agendar os posts do Assistente e acompanhar a fila.
// Facebook e YouTube agendam na própria rede; o Instagram sai deste computador na hora marcada.
'use strict';
let FILA = [];
const NOME_R = { youtube: 'YouTube Shorts', facebook: 'Facebook (Reels)', instagram: 'Instagram (Reels)' };
const BOLA_R = { youtube: 'yt', facebook: 'fb', instagram: 'ig' };
const ESTADO_R = {
  'na fila': ['⏳', 'na fila'], enviando: ['⬆️', 'enviando o vídeo…'], agendado: ['🗓', 'agendado na rede'],
  aguardando: ['⏰', 'aguardando a hora (sai deste computador)'], publicando: ['⬆️', 'publicando…'], publicado: ['✅', 'publicado'],
  atrasado: ['⚠️', 'atrasado'], erro: ['❌', 'não saiu'], cancelado: ['🚫', 'cancelado'],
};
const VIVO = ['na fila', 'enviando', 'agendado', 'aguardando', 'publicando', 'atrasado', 'erro'];
const fmtDH = d => new Date(d).toLocaleString('pt-BR', { weekday: 'short', day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' });

async function carregarFila() {
  try { FILA = (await pedir('publicacoes')) || []; } catch { FILA = []; }
  desenharFila();
  if (typeof AS !== 'undefined' && AS.length && !$('section[data-aba="assistente"]').hidden) marcarNaFila();
}

// (26/12/2026) quem entra no post do Instagram
const perfisFila = p => { const l = [...(p.mencoes || []).map(u => '@' + u), ...(p.marcarIg || []).map(u => '🏷 @' + u), ...(p.colaboradores || []).map(u => '🤝 @' + u)]; return l.length ? ' · 👥 ' + esc(l.join(' ')) : ''; };
// (1.0.6) outro post que ainda vai sair a menos de 2 h deste: aviso no cartão
const vivo = p => Object.values(p.redes || {}).some(r => ['na fila', 'enviando', 'agendado', 'aguardando', 'publicando'].includes(r.estado));
function pertoDe(p) {
  const t = new Date(p.quando), l = FILA.filter(x => x.id !== p.id && vivo(x) && Math.abs(new Date(x.quando) - t) < 2 * 3600e3);
  return l.length ? `<span class="as-ruim">⚠ ${l.length > 1 ? l.length + ' posts' : 'outro post'} a menos de 2 h deste (${l.map(x => fmtDH(x.quando)).join(', ')})</span> ` : '';
}
function desenharFila() {
  const probl = FILA.filter(p => Object.values(p.redes).some(r => r.estado === 'erro' || r.estado === 'atrasado')).length;
  $('#filaN').textContent = probl; $('#filaN').hidden = !probl;
  const vivas = FILA.filter(p => Object.values(p.redes).some(r => VIVO.includes(r.estado)));
  const feitas = FILA.filter(p => !vivas.includes(p)).sort((a, b) => new Date(b.quando) - new Date(a.quando));
  const igEspera = vivas.filter(p => ['na fila', 'aguardando'].includes(p.redes.instagram?.estado));
  $('#filaAviso').innerHTML = igEspera.length
    ? `<div class="bloco destaque">⏰ <b>${igEspera.length} post${igEspera.length > 1 ? 's' : ''} do Instagram</b> depende${igEspera.length > 1 ? 'm' : ''} deste computador ligado e do Clara Mídias aberto —
       o próximo em <b>${fmtDH(igEspera.map(p => p.quando).sort()[0])}</b>. Se fechar a janela, o programa oferece ficar minimizado perto do relógio.</div>` : '';
  const cartao = p => `<div class="bloco fila-item">
      <div class="bloco-topo"><h2>${fmtDH(p.quando)} · ${esc(p.titulo || p.nome)}</h2>
        <span class="cinza">${esc(p.nome)}${p.capa ? ' · com capa' : ''}${perfisFila(p)}</span></div>
      ${Object.entries(p.redes).map(([rede, r]) => {
        const [ic, nome] = ESTADO_R[r.estado] || ['', r.estado];
        const bts = [];
        if (r.link && ['agendado', 'publicado'].includes(r.estado)) bts.push(`<button type="button" class="as-copiar" data-fila-link="${esc(r.link)}">Abrir ↗</button>`);
        if (rede === 'youtube' && p.capa && r.aviso && r.aviso.startsWith('a capa não entrou') && ['agendado', 'publicado'].includes(r.estado)) bts.push(`<button type="button" class="as-copiar" data-fila-capa="${p.id}">🖼 Reenviar a capa</button>`);
        if (rede === 'instagram' && ['aguardando', 'atrasado', 'erro'].includes(r.estado)) bts.push(`<button type="button" class="pri" data-fila-agora="${p.id}" data-rede="${rede}">Publicar agora</button>`);
        else if (r.estado === 'erro') bts.push(`<button type="button" class="pri" data-fila-agora="${p.id}" data-rede="${rede}">Tentar de novo</button>`);
        if (['na fila', 'agendado', 'aguardando', 'atrasado', 'erro'].includes(r.estado)) bts.push(`<button type="button" class="perigo" data-fila-cancelar="${p.id}" data-rede="${rede}">Cancelar</button>`);
        return `<div class="fila-rede"><span class="bola ${BOLA_R[rede]}"></span> <b>${p.tipo === 'video' ? 'YouTube (vídeo' + (p.playlist ? ' · 📃 ' + esc(p.playlist) : '') + ')' : NOME_R[rede]}</b>
          <span class="fila-estado e-${r.estado.replace(' ', '-')}">${ic} ${nome}</span>
          ${r.erro ? `<span class="as-ruim">${esc(r.erro)}</span>` : ''}${r.aviso ? `<span class="cinza">· ${esc(r.aviso)}</span>` : ''}${r.depois && r.estado === 'na fila' ? `<span class="cinza">· tenta de novo ${fmtDH(r.depois)}</span>` : ''}
          <span class="fila-bts">${bts.join(' ')}</span></div>`;
      }).join('')}
      ${vivas.includes(p) && Object.values(p.redes).some(r => ['na fila', 'agendado', 'aguardando', 'atrasado'].includes(r.estado)) && !Object.values(p.redes).some(r => ['enviando', 'publicando'].includes(r.estado))
        ? `<div class="fila-bts" data-fila-hora-caixa="${p.id}">${pertoDe(p)}<button type="button" class="as-copiar" data-fila-hora="${p.id}">🕒 Mudar a hora</button></div>` : ''}
      ${vivas.includes(p) ? '' : `<div class="fila-bts"><button type="button" class="as-copiar" data-fila-tirar="${p.id}">Tirar da lista</button></div>`}
    </div>`;
  $('#filaLista').innerHTML = (vivas.length ? vivas.map(cartao).join('') : `<div class="vazio"><p class="grande">📤</p><p>Nada agendado.</p>
      <p class="cinza">No <b>✍ Assistente de post</b>, use <b>📤 Agendar</b> em cada corte (ou <b>Agendar todos</b>); vídeos longos, na aba <b>🎬 Vídeos</b>.</p></div>`)
    + (feitas.length ? `<details class="bloco"><summary>Já saíram ou foram canceladas (${feitas.length})</summary>${feitas.map(cartao).join('')}</details>` : '');
  $$('#filaLista [data-fila-link]').forEach(b => b.onclick = () => pedir('abrir', { url: b.dataset.filaLink }));
  $$('#filaLista [data-fila-agora]').forEach(b => b.onclick = async () => {
    if (b.dataset.rede === 'instagram' && !confirm('Publicar agora no Instagram?')) return;
    try { FILA = await pedir('publicarAgora', { id: b.dataset.filaAgora, rede: b.dataset.rede }); desenharFila(); aviso('Enviando…'); } catch (e) { aviso(e.message, true); }
  });
  $$('#filaLista [data-fila-capa]').forEach(b => b.onclick = async () => {
    b.disabled = true;
    try { FILA = await pedir('publicarCapa', { id: b.dataset.filaCapa }); desenharFila(); aviso('🖼 Capa enviada ao YouTube.'); } catch (e) { b.disabled = false; aviso(e.message, true); }
  });
  $$('#filaLista [data-fila-cancelar]').forEach(b => b.onclick = async () => {
    const p = FILA.find(x => x.id === b.dataset.filaCancelar), r = p?.redes[b.dataset.rede];
    const msg = r?.estado === 'agendado'
      ? `Cancelar o agendamento no ${NOME_R[b.dataset.rede]}?\n\nO vídeo já foi enviado e está guardado na rede esperando a hora: ele será APAGADO de lá (ainda não saiu para ninguém). O arquivo neste computador continua.`
      : `Cancelar a publicação no ${NOME_R[b.dataset.rede]}?`;
    if (!confirm(msg)) return;
    try { FILA = await pedir('publicarCancelar', { id: b.dataset.filaCancelar, rede: b.dataset.rede }); desenharFila(); aviso('Cancelado.'); } catch (e) { aviso(e.message, true); }
  });
  // (1.0.6) 🕒 mudar a hora de um post que ainda não saiu (YouTube e Facebook mudam na própria rede)
  $$('#filaLista [data-fila-hora]').forEach(b => b.onclick = () => {
    const p = FILA.find(x => x.id === b.dataset.filaHora); if (!p) return;
    const d = new Date(p.quando), loc = new Date(d - d.getTimezoneOffset() * 60e3).toISOString().slice(0, 16);
    const cx = b.parentElement;
    cx.innerHTML = `<input type="datetime-local" value="${loc}" style="width:auto"> <button type="button" class="pri">Salvar a hora</button> <button type="button" class="as-copiar">Desistir</button>`;
    const [inp, ok, nao] = [cx.querySelector('input'), ...cx.querySelectorAll('button')];
    nao.onclick = desenharFila;
    ok.onclick = async () => {
      const nova = new Date(inp.value); if (isNaN(nova)) return aviso('Escolha a data e a hora.', true);
      const perto = FILA.filter(x => x.id !== p.id && vivo(x) && Math.abs(new Date(x.quando) - nova) < 2 * 3600e3);
      if (perto.length && !confirm(`Já tem post perto dessa hora:\n${perto.map(x => '• ' + fmtDH(x.quando) + ' — ' + (x.titulo || x.nome)).join('\n')}\n\nMudar mesmo assim?`)) return;
      ok.disabled = true; ok.textContent = 'Mudando…';
      try {
        const r = await pedir('publicarMudarHora', { id: p.id, quando: nova.toISOString() });
        FILA = r.fila; desenharFila();
        aviso(r.aviso ? '⚠ ' + r.aviso : `🕒 Hora mudada para ${fmtDH(nova)}.`, !!r.aviso);
      } catch (e) { ok.disabled = false; ok.textContent = 'Salvar a hora'; aviso(e.message, true); }
    };
    inp.focus();
  });
  $$('#filaLista [data-fila-tirar]').forEach(b => b.onclick = async () => { try { FILA = await pedir('publicarRemover', { id: b.dataset.filaTirar }); desenharFila(); } catch (e) { aviso(e.message, true); } });
}

// no Assistente: mostra em cada corte se ele já está na fila
function marcarNaFila() {
  AS.forEach((c, i) => {
    const el = document.querySelector(`[data-na-fila="${i}"]`); if (!el) return;
    const ps = FILA.filter(p => p.corte === c.arquivo && Object.values(p.redes).some(r => r.estado !== 'cancelado'));
    el.innerHTML = ps.length ? ps.map(p => Object.entries(p.redes).filter(([, r]) => r.estado !== 'cancelado')
      .map(([rede, r]) => `<span class="selo-ok" title="${esc(fmtDH(p.quando))}">${(ESTADO_R[r.estado] || [''])[0]} ${NOME_R[rede].split(' ')[0]}: ${(ESTADO_R[r.estado] || ['', r.estado])[1]}</span>`).join(' ')).join(' ') : '';
  });
}

// ------------------------------------------------------------ agendar (janela)
let AG = [];   // itens da janela: { i, quando, dur }
const isoLocal = d => { const x = new Date(d); x.setMinutes(x.getMinutes() - x.getTimezoneOffset()); return x.toISOString().slice(0, 16); };

function abrirAgendar(idxs) {
  if (!idxs.length) return;
  const cfg = cfgAs(), m = EST?.meta || {}, sim = !!EST?.simular;
  const pode = {
    youtube: sim || !!EST?.yt?.conectado,
    facebook: sim || (!!m.conectado && !!m.configPublicar),
    instagram: sim || (!!m.conectado && !!m.temInstagram && !!m.configPublicar),
  };
  const porque = {
    youtube: 'conecte o YouTube em 🔌 Conexões',
    facebook: m.conectado ? 'falta a configuração de publicação (🔌 Conexões › Facebook, passo 3)' : 'conecte o Facebook em 🔌 Conexões',
    instagram: !m.conectado ? 'conecte o Facebook/Instagram em 🔌 Conexões' : !m.temInstagram ? 'a Página não tem Instagram ligado' : 'falta a configuração de publicação (🔌 Conexões › Facebook, passo 3)',
  };
  const quer = { youtube: cfg.yt !== false, facebook: cfg.ig !== false, instagram: cfg.ig !== false };
  AG = idxs.map(i => ({ i, quando: AS[i]._q || new Date(Date.now() + 3600e3), dur: null }));
  $('#agCorpo').innerHTML = `
    <div class="ag-redes">${['youtube', 'facebook', 'instagram'].map(r => `<label class="chk${pode[r] ? '' : ' cinza'}" title="${pode[r] ? '' : esc(porque[r])}">
      <input type="checkbox" data-ag-rede="${r}" ${pode[r] && quer[r] ? 'checked' : ''} ${pode[r] ? '' : 'disabled'}> <span class="bola ${BOLA_R[r]}"></span> ${NOME_R[r]}
      ${pode[r] ? '' : `<small>— ${esc(porque[r])}</small>`}</label>`).join('')}</div>
    <div class="bloco ag-perfis" id="agPerfis"></div>
    <table class="tabela ag-itens"><thead><tr><th>#</th><th>Quando</th><th>Post</th><th>Conferência</th></tr></thead><tbody>
    ${AG.map((a, k) => `<tr><td>${a.i + 1}</td><td><input type="datetime-local" data-ag-quando="${k}" value="${isoLocal(a.quando)}"></td>
      <td>${esc(AS[a.i].titCurto || AS[a.i].nome)}<br><small class="cinza">${esc(AS[a.i].nome)}${AS[a.i].capa ? ' · capa: ' + esc(AS[a.i].capa) : ' · <span class="as-ruim">sem capa gravada</span>'}</small></td>
      <td data-ag-conf="${k}"></td></tr>`).join('')}</tbody></table>
    <ul class="sugestoes">
      <li><b>YouTube e Facebook:</b> o vídeo vai agora e a própria rede publica na hora marcada (pode desligar o computador). Com menos de 15 minutos, publica na hora.</li>
      <li><b>Instagram:</b> sai <b>deste computador</b> na hora marcada — deixe-o ligado e o Clara Mídias aberto (pode minimizar).
        A capa no Instagram é o <b>quadro do vídeo</b> escolhido na capa (o Instagram não aceita imagem enviada do computador).</li>
    </ul>
    <div class="ag-prontidao"><b>Antes de publicar, confirme:</b>
      <label class="chk"><input type="checkbox" data-ag-ok> Revisei o título, o texto e o vídeo de cada post</label>
      <label class="chk"><input type="checkbox" data-ag-ok> Não aparece criança ou adolescente identificável sem autorização dos responsáveis</label>
      <label class="chk"><input type="checkbox" data-ag-ok> Só o som da celebração — sem música com direito autoral colocada por cima</label></div>
    <div class="botoes"><button type="button" class="pri" id="agConfirmar" disabled>📤 Agendar ${AG.length} post${AG.length > 1 ? 's' : ''}</button>
      <button type="button" data-fechar-ag>Voltar</button></div>`;
  $('#dlgAgendar').hidden = false;
  $$('#agCorpo [data-ag-quando]').forEach(inp => inp.onchange = () => { AG[+inp.dataset.agQuando].quando = new Date(inp.value); conferirAgendar(); });
  $$('#agCorpo [data-ag-rede], #agCorpo [data-ag-ok]').forEach(x => x.onchange = conferirAgendar);
  $('#agCorpo [data-fechar-ag]').onclick = () => $('#dlgAgendar').hidden = true;
  $('#agConfirmar').onclick = confirmarAgendar;
  desenharPerfis();
  // duração real do arquivo (o corte do Cast tem a vinheta além do trecho da homilia)
  AG.forEach(a => {
    const c = AS[a.i]; if (!c.url) return;
    const v = document.createElement('video'); v.preload = 'metadata'; v.muted = true; v.src = c.url;
    v.onloadedmetadata = () => { a.dur = v.duration; v.removeAttribute('src'); v.load(); conferirAgendar(); };
  });
  conferirAgendar();
}

// (26/12/2026) 👥 perfis no Instagram: lista da casa (preferencias.json, só neste computador) e como cada um entra no post
const MODO_P = { '': '— não marcar', legenda: '@ na legenda', marcar: '🏷 marcar no vídeo', colab: '🤝 colaborador' };
const usuarioIg = u => (u || '').trim().replace(/^@+/, '').toLowerCase();
const perfisCasa = () => (PREFS.perfisIg ||= ['pe.laurindoaguiar', 'pe.lidio_msf', 'coroinhassjoilha'].map(u => ({ u, modo: '' })));
function perfisAg() {
  const ps = perfisCasa(), d = { mencoes: [], marcarIg: [], colaboradores: [] };
  ps.forEach(p => { if (p.modo === 'legenda') d.mencoes.push(p.u); else if (p.modo === 'marcar') d.marcarIg.push(p.u); else if (p.modo === 'colab') d.colaboradores.push(p.u); });
  return d;
}
function desenharPerfis() {
  const box = $('#agPerfis'); if (!box) return;
  const ig = redesAg().includes('instagram'); box.hidden = !ig;
  const ps = perfisCasa();
  box.innerHTML = `<div class="bloco-topo"><h2>👥 Perfis no Instagram</h2><span class="cinza">vale para todos os posts desta janela</span></div>
    ${ps.length ? `<table class="tabela"><tbody>${ps.map((p, k) => `<tr><td><b>@${esc(p.u)}</b></td>
      <td><select data-perfil-modo="${k}">${Object.entries(MODO_P).map(([v, t]) => `<option value="${v}" ${(p.modo || '') === v ? 'selected' : ''}>${t}</option>`).join('')}</select></td>
      <td><button type="button" class="as-copiar" data-perfil-tirar="${k}" title="Tirar da lista">×</button></td></tr>`).join('')}</tbody></table>`
      : '<p class="cinza">Nenhum perfil na lista ainda.</p>'}
    <div class="botoes"><input id="agPerfilNovo" placeholder="@perfil (ex.: @coroinhassjoilha)" style="min-width:240px"> <button type="button" id="agPerfilAdd">＋ Pôr na lista</button></div>
    <ul class="sugestoes">
      <li><b>@ na legenda</b>: o nome entra no fim do texto e a pessoa recebe a notificação (até 20 por post).</li>
      <li><b>Marcar no vídeo</b>: o post vai para a aba “marcados” do perfil — <b>só perfil público</b>.</li>
      <li><b>Colaborador</b>: o Reel aparece também no perfil da pessoa depois que ela <b>aceitar o convite</b> no Instagram (até 3 por post).</li>
      <li>Se o Instagram recusar a marcação ou o convite, o post sai mesmo assim, com o @ na legenda (e o aviso aparece na fila).</li>
    </ul>`;
  $$('#agPerfis [data-perfil-modo]').forEach(s => s.onchange = () => { ps[+s.dataset.perfilModo].modo = s.value; salvarPrefs(); conferirAgendar(); });
  $$('#agPerfis [data-perfil-tirar]').forEach(b => b.onclick = () => { ps.splice(+b.dataset.perfilTirar, 1); salvarPrefs(); desenharPerfis(); conferirAgendar(); });
  const add = () => {
    const u = usuarioIg($('#agPerfilNovo').value);
    if (!/^[a-z0-9._]{1,30}$/.test(u)) return aviso('Escreva o nome do perfil do Instagram, ex.: @coroinhassjoilha', true);
    if (!ps.some(p => p.u === u)) ps.push({ u, modo: '' });
    salvarPrefs(); desenharPerfis(); conferirAgendar();
  };
  $('#agPerfilAdd').onclick = add;
  $('#agPerfilNovo').onkeydown = e => { if (e.key === 'Enter') add(); };
}

function redesAg() { return $$('#agCorpo [data-ag-rede]').filter(x => x.checked).map(x => x.dataset.agRede); }
function textosAg(c) {
  const s = c._s || sugerir(c, c._q), ed = c.ed || {};
  return { titulo: ed.tit || s.titulos[0] || c.nome, descYt: ed.dy ?? s.descYt, legenda: ed.lg ?? s.legenda, tags: ed.tg ?? s.tags };
}
function problemasAg(a, redes) {
  const c = AS[a.i], t = textosAg(c), dur = a.dur ?? (c.ini != null ? c.fim - c.ini : null), ruim = [], obs = [];
  redes = [...redes];
  const tirar = (r, msg) => { if (redes.includes(r)) { redes = redes.filter(x => x !== r); obs.unshift(msg); } };
  if (c.ausente || !c.url) ruim.push('o vídeo não está mais na pasta');
  if (dur != null && dur > 90) tirar('facebook', `não vai para o Facebook: Reels vão até 90 s e o vídeo tem ${dur.toFixed(0)} s`);
  if (dur != null && dur > 180) tirar('youtube', `não vai para o YouTube: Shorts vão até 3 min (o vídeo tem ${dur.toFixed(0)} s)`);
  if (!redes.length) ruim.push('nenhuma das redes marcadas aceita este vídeo');
  if (redes.includes('youtube') && t.titulo.length > 100) ruim.push(`YouTube: título com ${t.titulo.length} caracteres (máx. 100)`);
  if ((redes.includes('instagram') || redes.includes('facebook')) && t.legenda.length > 2200) ruim.push(`legenda com ${t.legenda.length} caracteres (o Instagram aceita 2.200)`);
  const nh = (t.legenda.match(/#[\p{L}\p{N}_]+/gu) || []).length;
  if (redes.includes('instagram') && nh > 30) ruim.push(`Instagram: ${nh} hashtags (máx. 30)`);
  if (redes.includes('instagram')) {
    const pf = perfisAg();
    if (pf.colaboradores.length > 3) ruim.push(`Instagram: ${pf.colaboradores.length} colaboradores (máx. 3)`);
    const na = new Set((t.legenda.match(/@[A-Za-z0-9._]+/g) || []).map(x => x.slice(1).toLowerCase()));
    pf.mencoes.forEach(u => na.add(u));
    if (na.size > 20) ruim.push(`Instagram: ${na.size} @ na legenda (máx. 20)`);
    const n = pf.mencoes.length + pf.marcarIg.length + pf.colaboradores.length;
    if (n) obs.push(`👥 ${n} ${n > 1 ? 'perfis' : 'perfil'} no Instagram`);
  }
  const q = a.quando, min = (q - Date.now()) / 60000;
  if (isNaN(q)) ruim.push('data e hora inválidas');
  else if (min < 1) obs.push('horário já passou: publica assim que confirmar');
  else if (min < 15 && redes.some(r => r !== 'instagram')) obs.push('menos de 15 min: YouTube/Facebook publicam já');
  if (!c.capa && redes.some(r => r !== 'instagram')) obs.push('sem capa gravada (fica um quadro do vídeo)');
  if (dur != null) obs.push(`${dur.toFixed(0)} s`);
  return { ruim, obs, redes };
}
function conferirAgendar() {
  const redes = redesAg(); let algumRuim = false;
  if ($('#agPerfis')) $('#agPerfis').hidden = !redes.includes('instagram');
  AG.forEach((a, k) => {
    const { ruim, obs } = problemasAg(a, redes); if (ruim.length) algumRuim = true;
    $(`[data-ag-conf="${k}"]`).innerHTML = ruim.map(x => `<div class="as-ruim">⚠ ${esc(x)}</div>`).join('') + (obs.length ? obs.filter(x => x.startsWith('não vai')).map(x => `<div class="as-aviso-ag">↷ ${esc(x)}</div>`).join('') + `<small class="cinza">${obs.filter(x => !x.startsWith('não vai')).map(esc).join(' · ')}</small>` : '') || '✓';
  });
  const ok = $$('#agCorpo [data-ag-ok]').every(x => x.checked);
  $('#agConfirmar').disabled = !ok || !redes.length || algumRuim;
  $('#agConfirmar').title = !redes.length ? 'escolha pelo menos uma rede' : algumRuim ? 'resolva os avisos em vermelho' : !ok ? 'confirme os três itens' : '';
}
async function confirmarAgendar() {
  const redes = redesAg(), b = $('#agConfirmar'); b.disabled = true;
  let ok = 0; const erros = [];
  for (const a of AG) {
    const c = AS[a.i], t = textosAg(c), redesItem = problemasAg(a, redes).redes;
    try {
      await pedir('publicarAgendar', {
        corte: c.arquivo, quando: a.quando.toISOString(), redes: redesItem, lote: typeof nomeLote === 'function' ? nomeLote() : '',
        capaMs: Math.round(((c.cp?.t ?? Math.min(6, ((c.fim ?? 18) - (c.ini ?? 0)) / 3))) * 1000), ...t,
        ...(redesItem.includes('instagram') ? perfisAg() : {}),
      });
      ok++;
    } catch (e) { erros.push(`#${a.i + 1}: ${e.message}`); }
  }
  $('#dlgAgendar').hidden = true;
  await carregarFila();
  if (erros.length) aviso(`${ok} agendado(s); não deu: ${erros.join(' | ')}`, true);
  else aviso(`${ok} post${ok > 1 ? 's' : ''} na fila. Acompanhe em 📤 Publicações.`);
}

carregarFila();
