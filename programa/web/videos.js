// Clara Mídias 1.1.0 — 👤 contas separadas e 🎬 vídeos longos do YouTube.
'use strict';

// ------------------------------------------------------------ contas
function desenharConta() {
  if (!EST?.conta) return;
  const varias = (EST.contas || []).length > 1;
  $('#btnConta').hidden = false;
  $('#contaNome').textContent = varias || !EST.conta.principal ? EST.conta.nome : 'Contas';
  document.title = 'Clara Mídias' + (varias ? ' — ' + EST.conta.nome : '');
}
function desenharContas() {
  $('#contasLista').innerHTML = (EST.contas || []).map(c => `<div class="conta-linha">
      <span class="nome"><b>${esc(c.nome)}</b>${c.principal ? ' <span class="cinza">· principal (nuvem da paróquia)</span>' : ''}
        ${c.atual ? ' <span class="cinza">· aberta nesta janela</span>' : c.outraJanela ? ' <span class="cinza">· aberta em outra janela</span>' : c.fundo ? ' <span class="cinza">· trabalhando no fundo ✓</span>' : ''}</span>
      ${c.atual ? '' : `<button type="button" class="pri" data-conta-abrir="${esc(c.id)}">Abrir</button>`}
      <button type="button" class="as-copiar" data-conta-renomear="${esc(c.id)}">Renomear</button>
      ${c.principal || c.atual ? '' : `<button type="button" class="perigo" data-conta-tirar="${esc(c.id)}">Tirar</button>`}
    </div>`).join('');
  $$('#contasLista [data-conta-abrir]').forEach(b => b.onclick = async () => {
    try { await pedir('contaTrocar', { id: b.dataset.contaAbrir }); aviso('Abrindo a outra conta…'); } catch (e) { aviso(e.message, true); }
  });
  $$('#contasLista [data-conta-renomear]').forEach(b => b.onclick = async () => {
    const c = EST.contas.find(x => x.id === b.dataset.contaRenomear);
    const nome = prompt('Novo nome da conta:', c?.nome || ''); if (!nome) return;
    try { EST = await pedir('contaRenomear', { id: c.id, nome }); desenharConta(); desenharContas(); } catch (e) { aviso(e.message, true); }
  });
  $$('#contasLista [data-conta-tirar]').forEach(b => b.onclick = async () => {
    const c = EST.contas.find(x => x.id === b.dataset.contaTirar);
    if (!confirm(`Tirar a conta "${c.nome}" do Clara Mídias?\n\nOs acessos às redes, os números e a fila dela vão para a Lixeira do Windows (dá para recuperar de lá). Nada é apagado nas redes.`)) return;
    try { EST = await pedir('contaTirar', { id: c.id }); desenharConta(); desenharContas(); aviso('Conta tirada (pasta na Lixeira).'); } catch (e) { aviso(e.message, true); }
  });
}
$('#btnConta').onclick = async () => { EST = await pedir('estado').catch(() => EST); desenharContas(); $('#dlgContas').hidden = false; };
$('#contaCriar').onclick = async () => {
  const nome = $('#contaNova').value.trim(); if (!nome) return aviso('Escreva o nome da conta.', true);
  try {
    EST = await pedir('contaCriar', { nome }); $('#contaNova').value = ''; desenharConta(); desenharContas();
    const nova = EST.contas[EST.contas.length - 1];
    if (confirm(`Conta "${nova.nome}" criada.\n\nAbrir agora para ligar as redes dela (aba 🔌 Conexões)?`)) await pedir('contaTrocar', { id: nova.id });
  } catch (e) { aviso(e.message, true); }
};
// o estado chega em comecar(); espera um pouco e desenha
(function esperarEstado() { if (EST?.conta) desenharConta(); else setTimeout(esperarEstado, 300); })();

// ------------------------------------------------------------ 🎬 vídeos longos
let VD = [];          // vídeos na tela, ainda não mandados para a fila
let VD_PL = null;     // playlists do canal
const VD_COMUM = { privacidade: 'public', categoria: '27', idioma: 'pt-BR', sintetico: false, primeiro: '', intervaloH: 24 };
const CATEGORIAS = { 27: 'Educação', 22: 'Pessoas e blogs', 29: 'ONGs e ativismo', 24: 'Entretenimento', 10: 'Música', 28: 'Ciência e tecnologia' };
const loc16 = d => { d = new Date(d); return new Date(d - d.getTimezoneOffset() * 60e3).toISOString().slice(0, 16); };

async function lerPlaylists(reler) {
  try { VD_PL = await pedir('ytPlaylists', { reler: !!reler }); } catch (e) { VD_PL = []; if (reler) aviso(e.message, true); }
  const dl = document.getElementById('vdPlLista') || Object.assign(document.body.appendChild(document.createElement('datalist')), { id: 'vdPlLista' });
  dl.innerHTML = (VD_PL || []).map(p => `<option value="${esc(p.titulo)}">${p.videos} vídeos</option>`).join('');
}
function proximaHora() { const d = new Date(Date.now() + 26 * 3600e3); d.setMinutes(0, 0, 0); if (d.getHours() < 8) d.setHours(10); return d; }
function distribuir() {
  // datas em sequência a partir do "primeiro", de X em X horas (só para os que ainda não têm data mexida à mão)
  let t = VD_COMUM.primeiro ? new Date(VD_COMUM.primeiro) : proximaHora();
  VD.forEach(v => { if (!v.quandoFixo) v.quando = loc16(t); t = new Date(+new Date(v.quando || t) + VD_COMUM.intervaloH * 3600e3); });
}
async function juntar(itens, comum) {
  if (comum) Object.assign(VD_COMUM, Object.fromEntries(Object.entries(comum).filter(([, v]) => v != null)));
  for (const it of itens) {
    if (VD.some(v => v.arquivo === it.arquivo)) continue;
    it.privacidade ??= VD_COMUM.privacidade; it.categoria ??= VD_COMUM.categoria; it.idioma ??= VD_COMUM.idioma; it.sintetico ??= VD_COMUM.sintetico;
    if (it.quando) { it.quando = loc16(it.quando); it.quandoFixo = true; }
    it.capaVer = it.capa ? await pedir('videosCapa', { arquivo: it.capa }).catch(() => null) : null;
    VD.push(it);
  }
  distribuir(); desenharVideos();
}
$('#vdAbrir').onclick = async () => { try { await juntar(await pedir('videosAbrir') || []); } catch (e) { aviso(e.message, true); } };
$('#vdLote').onclick = async () => {
  try {
    const r = await pedir('videosLote'); if (!r) return;
    const faltam = r.itens.filter(x => !x.existe).map(x => x.nome);
    await juntar(r.itens.filter(x => x.existe).map(x => ({ ...x, lote: r.nome })));
    aviso(`Lote "${r.nome}": ${r.itens.length - faltam.length} vídeo(s)` + (faltam.length ? ` · faltam os arquivos: ${faltam.join(', ')}` : ''), !!faltam.length);
  } catch (e) { aviso(e.message, true); }
};
$('#vdPlaylists').onclick = async () => {
  await trabalhar('Lendo as playlists do canal…', () => lerPlaylists(true));
  aviso(VD_PL?.length ? 'Playlists: ' + VD_PL.map(p => `${p.titulo} (${p.videos})`).join(' · ') : 'O canal ainda não tem playlists (o Clara Mídias cria a que você escrever).');
};

function problemasVd(v) {
  const p = [];
  if (!v.titulo?.trim()) p.push('falta o título'); else if (v.titulo.length > 100) p.push(`título com ${v.titulo.length} letras (máx. 100)`);
  if ((v.descricao || '').length > 4900) p.push('descrição longa demais');
  if ((v.tags || '').length > 480) p.push('tags passam de 480 letras (as últimas ficam de fora)');
  if (/[<>]/.test(v.titulo + v.descricao)) p.push('o YouTube não aceita < e > (o Clara Mídias tira)');
  if (!v.quando) p.push('falta a data');
  return p;
}
function desenharVideos() {
  if (!$('#vdComum')) return;
  const semYt = !EST?.yt?.conectado && !EST?.simular;
  $('#vdComum').innerHTML = !VD.length ? '' : `<div class="bloco">
      ${semYt ? '<p class="as-ruim">⚠ O YouTube desta conta não está conectado (aba 🔌 Conexões).</p>' : ''}
      <div class="vd-campos">
        <label>Quem pode ver <select data-vdc="privacidade">
          <option value="public">Público (na data marcada)</option><option value="unlisted">Não listado (só com o link)</option><option value="private">Privado</option></select></label>
        <label>Categoria <select data-vdc="categoria">${Object.entries(CATEGORIAS).map(([k, n]) => `<option value="${k}">${n}</option>`).join('')}</select></label>
        <label>Primeiro vídeo em <input type="datetime-local" data-vdc="primeiro" value="${VD_COMUM.primeiro || loc16(proximaHora())}"></label>
        <label>Depois, um a cada <select data-vdc="intervaloH">${[[6, '6 horas'], [12, '12 horas'], [24, '1 dia'], [48, '2 dias'], [72, '3 dias'], [168, '1 semana']].map(([h, n]) => `<option value="${h}">${n}</option>`).join('')}</select></label>
        <label class="largo chk" style="flex-direction:row;gap:6px"><input type="checkbox" data-vdc="sintetico"> Voz ou imagem feita por IA (o YouTube pede esse aviso: "conteúdo alterado ou sintético")</label>
      </div>
      <div class="botoes"><button type="button" id="vdMandar" class="pri">📤 Mandar ${VD.length} vídeo(s) para a fila</button> <button type="button" id="vdLimpar">Limpar</button></div>
    </div>`;
  $$('[data-vdc]').forEach(el => {
    const k = el.dataset.vdc;
    if (el.type === 'checkbox') el.checked = !!VD_COMUM[k]; else if (k !== 'primeiro') el.value = String(VD_COMUM[k]);
    el.onchange = () => {
      VD_COMUM[k] = el.type === 'checkbox' ? el.checked : k === 'intervaloH' ? +el.value : el.value;
      if (k === 'privacidade' || k === 'categoria' || k === 'sintetico') VD.forEach(v => v[k] = VD_COMUM[k]);
      if (k === 'primeiro' || k === 'intervaloH') { VD.forEach(v => v.quandoFixo = false); distribuir(); }
      desenharVideos();
    };
  });
  $('#vdLista').innerHTML = !VD.length ? `<div class="vazio"><p class="grande">🎬</p><p>Nenhum vídeo escolhido.</p>
      <p class="cinza">Dica: um arquivo .jpg (capa) e um .srt (legendas) com o mesmo nome do vídeo, na mesma pasta, entram sozinhos.</p></div>`
    : VD.map((v, i) => {
      const pr = problemasVd(v);
      return `<div class="bloco vd-item" data-vd="${i}">
        <div>${v.capaVer ? `<img src="${v.capaVer}" alt="">` : '<div class="cinza" style="width:160px;aspect-ratio:16/9;display:grid;place-items:center;border:1px dashed #0003;border-radius:6px">sem capa</div>'}
          <div class="botoes" style="justify-content:flex-start;margin-top:4px"><button type="button" class="as-copiar" data-vd-capa>🖼 Capa…</button><button type="button" class="as-copiar" data-vd-leg>💬 Legendas…</button></div>
          <div class="cinza vd-conta">${esc(v.nome)} · ${v.mb} MB${v.legendas ? '<br>💬 ' + esc(v.legendas.split(/[\\/]/).pop()) : ''}</div></div>
        <div class="vd-campos">
          <label class="largo">Título (${(v.titulo || '').length}/100) <input type="text" data-vf="titulo" value="${esc(v.titulo)}" maxlength="100"></label>
          <label class="largo">Descrição <textarea data-vf="descricao">${esc(v.descricao)}</textarea></label>
          <label>Tags (separadas por vírgula) <input type="text" data-vf="tags" value="${esc(v.tags)}"></label>
          <label>Playlist (escolha ou escreva uma nova) <input type="text" data-vf="playlist" list="vdPlLista" value="${esc(v.playlist)}"></label>
          <label>Quando <input type="datetime-local" data-vf="quando" value="${esc(v.quando)}"></label>
          <label>Quem pode ver <select data-vf="privacidade"><option value="public">Público</option><option value="unlisted">Não listado</option><option value="private">Privado</option></select></label>
          <div class="largo">${pr.length ? `<span class="as-ruim">⚠ ${esc(pr.join(' · '))}</span>` : '<span class="cinza">✓ pronto</span>'}
            <button type="button" class="as-copiar" data-vd-tirar style="float:right">Tirar da lista</button></div>
        </div></div>`;
    }).join('');
  $$('#vdLista [data-vd]').forEach(cx => {
    const v = VD[+cx.dataset.vd];
    cx.querySelector('[data-vf="privacidade"]').value = v.privacidade || 'public';
    cx.querySelectorAll('[data-vf]').forEach(el => el.onchange = () => {
      v[el.dataset.vf] = el.value; if (el.dataset.vf === 'quando') v.quandoFixo = true;
      if (['titulo', 'quando'].includes(el.dataset.vf)) desenharVideos();
    });
    cx.querySelector('[data-vd-tirar]').onclick = () => { VD.splice(+cx.dataset.vd, 1); desenharVideos(); };
    cx.querySelector('[data-vd-capa]').onclick = async () => { const a = await pedir('videosArquivo', { tipo: 'capa' }); if (!a) return; v.capa = a; v.capaVer = await pedir('videosCapa', { arquivo: a }); desenharVideos(); };
    cx.querySelector('[data-vd-leg]').onclick = async () => { const a = await pedir('videosArquivo', { tipo: 'legendas' }); if (!a) return; v.legendas = a; desenharVideos(); };
  });
  if (!VD.length) return;
  $('#vdLimpar').onclick = () => { if (confirm('Tirar todos os vídeos desta lista? (Os arquivos continuam na pasta.)')) { VD = []; desenharVideos(); } };
  $('#vdMandar').onclick = async () => {
    const ruins = VD.filter(v => problemasVd(v).some(p => /falta|máx|longa/.test(p)));
    if (ruins.length) return aviso('Confira antes: ' + ruins.map(v => v.nome).join(', '), true);
    const resumo = VD.map(v => `• ${new Date(v.quando).toLocaleString('pt-BR', { weekday: 'short', day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' })} — ${v.titulo}${v.playlist ? ' [' + v.playlist + ']' : ''}`).join('\n');
    if (!confirm(`Mandar para a fila do YouTube (${EST?.conta?.nome || ''})?\n\n${resumo}\n\nOs públicos sobem até 20 h antes da data e o YouTube publica na hora marcada.`)) return;
    try {
      const itens = VD.map(v => ({ arquivo: v.arquivo, titulo: v.titulo, descricao: v.descricao, tags: v.tags, playlist: v.playlist, privacidade: v.privacidade,
        quando: new Date(v.quando).toISOString(), capa: v.capa || '', legendas: v.legendas || '', idioma: v.idioma, categoria: v.categoria, sintetico: !!v.sintetico, lote: v.lote || '' }));
      FILA = await pedir('videosAgendar', { itens });
      VD = []; desenharVideos(); irPara('fila'); desenharFila();
      aviso(`🎬 ${itens.length} vídeo(s) na fila.`);
    } catch (e) { aviso(e.message, true); }
  };
}
// ao abrir a aba: lê as playlists (uma vez) e desenha
$$('.abas button[data-aba="videos"]').forEach(b => b.addEventListener('click', () => { if (VD_PL === null) lerPlaylists(false); desenharVideos(); }));
