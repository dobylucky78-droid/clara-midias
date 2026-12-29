// Clara Mídias 1.1.0 — 🛠 manutenção do canal do YouTube e 🧭 assistente da conta (ligar pelo menos uma rede).
'use strict';

// ============================================================ 🛠 CANAL
let CN = null;                 // { canal, videos, playlists, secoes, simular }
let CN_SEL = new Set();        // vídeos marcados
let CN_FILTRO = { texto: '', tipo: '', aviso: '' };
const CATS_YT = { 1: 'Filmes e animação', 10: 'Música', 19: 'Viagens e eventos', 22: 'Pessoas e blogs', 24: 'Entretenimento', 25: 'Notícias e política', 26: 'Guias e estilo', 27: 'Educação', 28: 'Ciência e tecnologia', 29: 'ONGs e ativismo' };
const PRIV_N = { public: 'Público', unlisted: 'Não listado', private: 'Privado' };
const plNome = id => CN?.playlists.find(p => p.id === id)?.titulo || id;
const dataCurta = d => new Date(d).toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit', year: '2-digit' });

// avisos: o que costuma faltar num canal bem cuidado (só leitura; nada é mudado sozinho)
const AVISOS_V = {
  semDesc: ['📝', 'sem descrição (ou muito curta)', v => (v.descricao || '').trim().length < 40],
  semTags: ['🏷', 'sem tags', v => !v.tags.length],
  semPl: ['📃', 'fora de qualquer playlist', v => !v.playlists.length && v.tipo !== 'short'],
  semIdioma: ['🌐', 'sem idioma definido', v => !v.idioma],
  semLeg: ['💬', 'sem legendas (vídeos com fala)', v => !v.temLegenda && v.tipo === 'video' && v.duracaoS > 60],
  tituloLongo: ['✂', 'título com mais de 70 letras (corta na lista)', v => v.titulo.length > 70],
  naoListado: ['👁', 'não listado ou privado há mais de 30 dias', v => v.privacidade !== 'public' && !v.agendado && Date.now() - new Date(v.publicado) > 30 * 864e5],
};
function avisosDoCanal() {
  if (!CN) return [];
  const c = CN.canal, l = [];
  if ((c.descricao || '').trim().length < 100) l.push('O "sobre" do canal está vazio ou muito curto — conte quem é o canal e o que tem nele.');
  if (!(c.palavrasChave || '').trim()) l.push('O canal não tem palavras-chave.');
  if (!c.trailer) l.push('Sem trailer para quem ainda não é inscrito (um vídeo curto de apresentação).');
  if (!c.pais) l.push('País do canal não definido.');
  if (!c.temBanner) l.push('Sem banner no alto da página do canal (isso se muda no YouTube Studio).');
  if (!CN.playlists.length) l.push('O canal não tem playlists — elas ajudam a pessoa a ver o vídeo seguinte.');
  if (CN.secoes.filter(s => s.tipo === 'singlePlaylist' || s.tipo === 'multiplePlaylists').length === 0 && CN.playlists.length) l.push('A página do canal não mostra nenhuma playlist (seções).');
  return l;
}
function contarAvisos() { return Object.fromEntries(Object.keys(AVISOS_V).map(k => [k, CN.videos.filter(AVISOS_V[k][2]).length])); }

async function lerCanal(sozinho) {
  if (!EST?.yt?.conectado && !EST?.demo) { if (!sozinho) aviso('Conecte o YouTube desta conta na aba 🔌 Conexões.', true); desenharCanal(); return; }
  try {
    CN = await trabalhar('Lendo o canal…', () => pedir('canalLer'));
    CN.lido = new Date(); CN_SEL = new Set([...CN_SEL].filter(id => CN.videos.some(v => v.id === id)));
    desenharCanal();
  } catch (e) { aviso(e.message, true); }
}
$('#cnLer').onclick = () => lerCanal(false);
$$('.abas button[data-aba="canal"]').forEach(b => b.addEventListener('click', () => { if (!CN) lerCanal(true); else desenharCanal(); }));

function desenharCanal() {
  const cx = $('#cnCorpo'); if (!cx) return;
  if (!CN) {
    cx.innerHTML = `<div class="vazio"><p class="grande">🛠</p><p>${EST?.yt?.conectado || EST?.demo ? 'Clique em <b>⟳ Ler o canal</b>.' : 'Conecte o YouTube desta conta na aba <b>🔌 Conexões</b>.'}</p></div>`;
    $('#canalN').hidden = true; return;
  }
  $('#cnLido').textContent = 'lido ' + haQuanto(CN.lido) + (CN.simular ? ' · cópia de teste: as mudanças são só simuladas' : '');
  const c = CN.canal, av = contarAvisos(), avc = avisosDoCanal();
  const totalAv = avc.length + Object.values(av).reduce((a, b) => a + (b ? 1 : 0), 0);
  $('#canalN').textContent = totalAv; $('#canalN').hidden = !totalAv;
  cx.innerHTML = `
    <div class="bloco"><div class="bloco-topo"><h2>${c.foto ? `<img src="${esc(c.foto)}" style="width:28px;border-radius:50%;vertical-align:middle"> ` : ''}${esc(c.titulo)} <span class="cinza">${esc(c.endereco)}</span></h2></div>
      <div class="cn-grade">
        <div class="cn-num"><b>${curto(c.inscritos)}</b>inscritos</div><div class="cn-num"><b>${num(CN.videos.length)}</b>vídeos</div>
        <div class="cn-num"><b>${curto(c.views)}</b>visualizações</div><div class="cn-num"><b>${CN.playlists.length}</b>playlists</div></div></div>

    <div class="bloco"><h2>⚠ O que pode melhorar</h2>
      ${avc.map(t => `<div class="cn-aviso">• ${esc(t)}</div>`).join('')}
      ${Object.entries(AVISOS_V).filter(([k]) => av[k]).map(([k, [ic, txt]]) => `<div class="cn-aviso">${ic} <b>${av[k]}</b> vídeo(s) ${txt}
          <button type="button" class="as-copiar" data-cn-av="${k}">Ver e arrumar</button></div>`).join('')}
      ${!totalAv ? '<p class="cinza">✓ Nada a apontar.</p>' : ''}</div>

    <details class="bloco" ${avc.length ? 'open' : ''}><summary><b>📝 Sobre o canal</b></summary>
      <div class="vd-campos" style="margin-top:8px">
        <label class="largo">Descrição do canal (${(c.descricao || '').length}/1000) <textarea id="cnDesc" maxlength="1000">${esc(c.descricao)}</textarea></label>
        <label class="largo">Palavras-chave (separadas por espaço; expressões entre aspas) <input type="text" id="cnPal" value="${esc(c.palavrasChave)}"></label>
        <label>País (sigla, ex.: BR) <input type="text" id="cnPais" maxlength="2" value="${esc(c.pais)}"></label>
        <label>Idioma do canal <input type="text" id="cnIdi" value="${esc(c.idioma)}" placeholder="pt-BR"></label>
        <label class="largo">Trailer para quem não é inscrito <select id="cnTrailer"><option value="">(nenhum)</option>
          ${CN.videos.filter(v => v.privacidade === 'public').map(v => `<option value="${v.id}" ${v.id === c.trailer ? 'selected' : ''}>${esc(v.titulo)}</option>`).join('')}</select></label>
      </div>
      <div class="botoes"><button type="button" id="cnSalvarSobre" class="pri">Salvar no YouTube</button></div></details>

    <details class="bloco"><summary><b>📃 Playlists (${CN.playlists.length})</b></summary>
      ${CN.playlists.map(p => `<div class="cn-pl"><span class="nome"><b>${esc(p.titulo)}</b> <span class="cinza">· ${p.videos} vídeos · ${PRIV_N[p.privacidade] || p.privacidade}</span></span>
          <button type="button" class="as-copiar" data-pl-ver="${p.id}">Ver vídeos</button>
          <button type="button" class="as-copiar" data-pl-ed="${p.id}">Editar</button>
          <button type="button" class="perigo" data-pl-apagar="${p.id}">Apagar</button></div>`).join('') || '<p class="cinza">Nenhuma playlist.</p>'}
      <div class="rel-linha" style="margin-top:8px"><label>Playlist nova <input type="text" id="cnPlNova" maxlength="150" placeholder="ex.: Tutoriais"></label>
        <select id="cnPlNovaPriv"><option value="public">Pública</option><option value="unlisted">Não listada</option><option value="private">Privada</option></select>
        <button type="button" id="cnPlCriar">➕ Criar</button></div></details>

    <details class="bloco"><summary><b>🧱 Seções da página do canal (${CN.secoes.length})</b></summary>
      <p class="cinza">O que aparece na página inicial do canal, na ordem. Algumas seções o YouTube monta sozinho (envios recentes, populares).</p>
      ${CN.secoes.map(s => `<div class="cn-pl"><span class="nome">${s.posicao + 1}. ${esc(nomeSecao(s))}</span>
          <button type="button" class="perigo" data-sec-tirar="${s.id}">Tirar</button></div>`).join('') || '<p class="cinza">Nenhuma seção.</p>'}
      <div class="rel-linha" style="margin-top:8px"><label>Mostrar a playlist <select id="cnSecPl">${CN.playlists.map(p => `<option value="${p.id}">${esc(p.titulo)}</option>`).join('')}</select></label>
        <button type="button" id="cnSecCriar" ${CN.playlists.length ? '' : 'disabled'}>➕ Pôr na página do canal</button></div></details>

    <div class="bloco"><h2>🎞 Vídeos</h2>
      <div class="cn-barra">
        <input type="search" id="cnBusca" placeholder="procurar no título" value="${esc(CN_FILTRO.texto)}" style="flex:1;min-width:160px">
        <select id="cnTipo"><option value="">todos os tipos</option><option value="video">vídeos</option><option value="short">Shorts</option><option value="live">lives</option></select>
        <select id="cnAviso"><option value="">sem filtro de aviso</option>${Object.entries(AVISOS_V).map(([k, [ic, t]]) => `<option value="${k}">${ic} ${t}</option>`).join('')}</select>
        <span class="cinza" id="cnSelN"></span>
        <button type="button" id="cnMarcar">Marcar os da lista</button><button type="button" id="cnDesmarcar">Desmarcar</button>
        <button type="button" id="cnEditarSel" class="pri">✏ Editar marcados</button></div>
      <table class="cn-tab"><thead><tr><th></th><th></th><th>Título</th><th>Data</th><th>Quem vê</th><th>Tags</th><th>Playlists</th><th>Views</th></tr></thead><tbody id="cnLinhas"></tbody></table></div>`;
  $('#cnTipo').value = CN_FILTRO.tipo; $('#cnAviso').value = CN_FILTRO.aviso;
  desenharLinhasCanal();
  $('#cnBusca').oninput = e => { CN_FILTRO.texto = e.target.value; desenharLinhasCanal(); };
  $('#cnTipo').onchange = e => { CN_FILTRO.tipo = e.target.value; desenharLinhasCanal(); };
  $('#cnAviso').onchange = e => { CN_FILTRO.aviso = e.target.value; desenharLinhasCanal(); };
  $$('[data-cn-av]').forEach(b => b.onclick = () => { CN_FILTRO = { texto: '', tipo: '', aviso: b.dataset.cnAv }; desenharCanal(); CN_SEL = new Set(cnFiltrados().map(v => v.id)); desenharLinhasCanal(); $('#cnLinhas').scrollIntoView({ behavior: 'smooth', block: 'center' }); });
  $('#cnMarcar').onclick = () => { cnFiltrados().forEach(v => CN_SEL.add(v.id)); desenharLinhasCanal(); };
  $('#cnDesmarcar').onclick = () => { CN_SEL.clear(); desenharLinhasCanal(); };
  $('#cnEditarSel').onclick = () => CN_SEL.size ? abrirEdicao([...CN_SEL]) : aviso('Marque os vídeos primeiro.', true);
  $('#cnSalvarSobre').onclick = async () => {
    const d = { descricao: $('#cnDesc').value, palavras: $('#cnPal').value, pais: $('#cnPais').value, idioma: $('#cnIdi').value, trailer: $('#cnTrailer').value };
    if (!confirm('Salvar o "sobre" do canal no YouTube?')) return;
    try { await trabalhar('Salvando…', () => pedir('canalSalvar', d)); Object.assign(CN.canal, { descricao: d.descricao, palavrasChave: d.palavras, pais: d.pais.toUpperCase(), idioma: d.idioma, trailer: d.trailer }); desenharCanal(); aviso('Sobre do canal salvo.'); }
    catch (e) { aviso(e.message, true); }
  };
  $('#cnPlCriar').onclick = async () => {
    const titulo = $('#cnPlNova').value.trim(); if (!titulo) return aviso('Escreva o nome da playlist.', true);
    try { await trabalhar('Criando…', () => pedir('canalPlCriar', { titulo, descricao: '', privacidade: $('#cnPlNovaPriv').value })); aviso('Playlist criada.'); lerCanal(true); } catch (e) { aviso(e.message, true); }
  };
  $$('[data-pl-ver]').forEach(b => b.onclick = () => { CN_FILTRO = { texto: '', tipo: '', aviso: 'pl:' + b.dataset.plVer }; desenharCanal(); $('#cnLinhas').scrollIntoView({ behavior: 'smooth', block: 'center' }); });
  $$('[data-pl-ed]').forEach(b => b.onclick = () => editarPlaylist(CN.playlists.find(p => p.id === b.dataset.plEd)));
  $$('[data-pl-apagar]').forEach(b => b.onclick = async () => {
    const p = CN.playlists.find(x => x.id === b.dataset.plApagar);
    if (!confirm(`Apagar a playlist "${p.titulo}" no YouTube?\n\nOs ${p.videos} vídeos continuam no canal; só a lista some. Não dá para desfazer.`)) return;
    try { await trabalhar('Apagando…', () => pedir('canalPlApagar', { id: p.id })); aviso('Playlist apagada.'); lerCanal(true); } catch (e) { aviso(e.message, true); }
  });
  $$('[data-sec-tirar]').forEach(b => b.onclick = async () => {
    if (!confirm('Tirar esta seção da página do canal? (Os vídeos e playlists continuam.)')) return;
    try { await trabalhar('Tirando…', () => pedir('canalSecaoApagar', { id: b.dataset.secTirar })); lerCanal(true); } catch (e) { aviso(e.message, true); }
  });
  $('#cnSecCriar').onclick = async () => {
    try { await trabalhar('Pondo na página do canal…', () => pedir('canalSecaoCriar', { playlist: $('#cnSecPl').value })); aviso('Seção criada.'); lerCanal(true); } catch (e) { aviso(e.message, true); }
  };
}
function nomeSecao(s) {
  const T = { recentUploads: 'Envios recentes', popularUploads: 'Envios populares', singlePlaylist: 'Playlist', multiplePlaylists: 'Várias playlists', allPlaylists: 'Todas as playlists', subscriptions: 'Inscrições', multipleChannels: 'Canais', completedEvents: 'Lives que já passaram', liveEvents: 'Ao vivo agora', upcomingEvents: 'Próximas lives' };
  return (s.titulo ? s.titulo + ' — ' : '') + (T[s.tipo] || s.tipo) + (s.playlists?.length ? ': ' + s.playlists.map(plNome).join(', ') : '');
}
function cnFiltrados() {
  const t = CN_FILTRO.texto.trim().toLowerCase(), a = CN_FILTRO.aviso;
  return CN.videos.filter(v => (!t || v.titulo.toLowerCase().includes(t)) && (!CN_FILTRO.tipo || v.tipo === CN_FILTRO.tipo)
    && (!a || (a.startsWith('pl:') ? v.playlists.includes(a.slice(3)) : AVISOS_V[a][2](v))));
}
function desenharLinhasCanal() {
  const l = cnFiltrados();
  $('#cnSelN').textContent = `${l.length} na lista · ${CN_SEL.size} marcado(s)`;
  $('#cnLinhas').innerHTML = l.slice(0, 400).map(v => `<tr>
      <td><input type="checkbox" data-cn-sel="${v.id}" ${CN_SEL.has(v.id) ? 'checked' : ''}></td>
      <td>${v.miniatura ? `<img src="${esc(v.miniatura)}" alt="">` : ''}</td>
      <td><a href="#" data-cn-ed="${v.id}">${esc(v.titulo)}</a> <span class="cinza">${NOME_TIPO[v.tipo] || ''}</span>
        ${Object.entries(AVISOS_V).filter(([, x]) => x[2](v)).map(([, x]) => `<span title="${esc(x[1])}">${x[0]}</span>`).join('')}</td>
      <td>${dataCurta(v.publicado)}${v.agendado ? '<br><span class="cinza">🗓 ' + dataCurta(v.agendado) + '</span>' : ''}</td>
      <td>${PRIV_N[v.privacidade] || v.privacidade}</td><td>${v.tags.length}</td>
      <td class="cinza">${v.playlists.map(plNome).map(esc).join(', ')}</td><td>${curto(v.views)}</td></tr>`).join('')
    + (l.length > 400 ? `<tr><td colspan="8" class="cinza">… e mais ${l.length - 400} (use a busca)</td></tr>` : '');
  $$('[data-cn-sel]').forEach(c => c.onchange = () => { c.checked ? CN_SEL.add(c.dataset.cnSel) : CN_SEL.delete(c.dataset.cnSel); $('#cnSelN').textContent = `${l.length} na lista · ${CN_SEL.size} marcado(s)`; });
  $$('[data-cn-ed]').forEach(a => a.onclick = e => { e.preventDefault(); abrirEdicao([a.dataset.cnEd]); });
}

function editarPlaylist(p) {
  $('#cnvTitulo').textContent = '📃 Playlist';
  $('#cnvCorpo').innerHTML = `<div class="vd-campos">
      <label class="largo">Nome <input type="text" id="plT" maxlength="150" value="${esc(p.titulo)}"></label>
      <label class="largo">Descrição <textarea id="plD">${esc(p.descricao)}</textarea></label>
      <label>Quem pode ver <select id="plP"><option value="public">Pública</option><option value="unlisted">Não listada</option><option value="private">Privada</option></select></label></div>
    <div class="botoes"><button type="button" id="plOk" class="pri">Salvar no YouTube</button></div>`;
  $('#plP').value = p.privacidade || 'public';
  $('#plOk').onclick = async () => {
    try { await trabalhar('Salvando…', () => pedir('canalPlEditar', { id: p.id, titulo: $('#plT').value, descricao: $('#plD').value, privacidade: $('#plP').value })); $('#dlgCnVideos').hidden = true; aviso('Playlist salva.'); lerCanal(true); }
    catch (e) { aviso(e.message, true); }
  };
  $('#dlgCnVideos').hidden = false;
}

// editar um vídeo (todos os campos) ou vários (operações em lote)
function abrirEdicao(ids) {
  const um = ids.length === 1 ? CN.videos.find(v => v.id === ids[0]) : null;
  const catOpts = sel => `<option value="">${um ? '' : '(não mexer)'}</option>` + Object.entries(CATS_YT).map(([k, n]) => `<option value="${k}" ${k === sel ? 'selected' : ''}>${n}</option>`).join('');
  const plOpts = `<option value="">(não mexer)</option>` + CN.playlists.map(p => `<option value="${p.id}">${esc(p.titulo)}</option>`).join('');
  $('#cnvTitulo').textContent = um ? '✏ ' + um.titulo : `✏ Editar ${ids.length} vídeos de uma vez`;
  $('#cnvCorpo').innerHTML = um ? `<div class="vd-campos">
      <label class="largo">Título (<span id="evN">${um.titulo.length}</span>/100) <input type="text" id="evT" maxlength="100" value="${esc(um.titulo)}"></label>
      <label class="largo">Descrição <textarea id="evD" style="min-height:160px">${esc(um.descricao)}</textarea></label>
      <label class="largo">Tags (separadas por vírgula) <input type="text" id="evG" value="${esc(um.tags.join(', '))}"></label>
      <label>Categoria <select id="evC">${catOpts(um.categoria)}</select></label>
      <label>Idioma <input type="text" id="evI" value="${esc(um.idioma)}" placeholder="pt-BR"></label>
      <label>Quem pode ver <select id="evP" ${um.agendado ? 'disabled title="agendado: muda pela fila 📤 ou no YouTube Studio"' : ''}><option value="public">Público</option><option value="unlisted">Não listado</option><option value="private">Privado</option></select></label>
      <label>Pôr na playlist <select id="evL">${plOpts}</select></label>
      <div class="largo cinza">Playlists: ${um.playlists.map(plNome).map(esc).join(', ') || 'nenhuma'} · <a href="#" id="evAbrir">abrir no YouTube ↗</a></div></div>`
    : `<p class="cinza">Só muda o que você preencher. Vídeos agendados não mudam "quem pode ver". Cada vídeo alterado gasta 50 da cota do dia (≈ ${ids.length * 50} aqui).</p>
      <div class="vd-campos">
      <label>Acrescentar tags <input type="text" id="elTp" placeholder="ex.: missa, paróquia"></label>
      <label>Tirar tags <input type="text" id="elTt" placeholder="ex.: teste"></label>
      <label class="largo">Acrescentar ao fim da descrição (se ainda não tiver) <textarea id="elR" placeholder="ex.: Site: … · Inscreva-se no canal"></textarea></label>
      <label>Trocar na descrição o texto <input type="text" id="elDe"></label><label>por <input type="text" id="elPor"></label>
      <label>Categoria <select id="elC">${catOpts('')}</select></label>
      <label>Idioma <input type="text" id="elI" placeholder="(não mexer) ex.: pt-BR"></label>
      <label>Quem pode ver <select id="elP"><option value="">(não mexer)</option><option value="public">Público</option><option value="unlisted">Não listado</option><option value="private">Privado</option></select></label>
      <label>Pôr na playlist <select id="elL">${plOpts}</select></label></div>`;
  $('#cnvCorpo').insertAdjacentHTML('beforeend', `<div class="botoes"><button type="button" id="evOk" class="pri">Salvar no YouTube</button> <button type="button" data-fechar-cnv>Cancelar</button></div><div id="evRes"></div>`);
  $('[data-fechar-cnv]').onclick = () => $('#dlgCnVideos').hidden = true;
  const lista = s => s.split(',').map(x => x.trim()).filter(Boolean);
  if (um) {
    $('#evP').value = um.privacidade;
    $('#evT').oninput = e => $('#evN').textContent = e.target.value.length;
    $('#evAbrir').onclick = e => { e.preventDefault(); pedir('abrir', { url: 'https://www.youtube.com/watch?v=' + um.id }); };
  }
  $('#evOk').onclick = async () => {
    const d = { ids };
    if (um) {
      Object.assign(d, { titulo: $('#evT').value, descricao: $('#evD').value, tags: lista($('#evG').value), categoria: $('#evC').value, idioma: $('#evI').value.trim(), playlist: $('#evL').value });
      if (!um.agendado) d.privacidade = $('#evP').value;
      if (!d.titulo.trim()) return aviso('O título não pode ficar vazio.', true);
    } else {
      Object.assign(d, { tagsPor: lista($('#elTp').value), tagsTirar: lista($('#elTt').value), rodape: $('#elR').value.trim(), trocarDe: $('#elDe').value, trocarPor: $('#elPor').value,
        categoria: $('#elC').value, privacidade: $('#elP').value, playlist: $('#elL').value });
      if ($('#elI').value.trim()) d.idioma = $('#elI').value.trim();
      const algo = d.tagsPor.length || d.tagsTirar.length || d.rodape || d.trocarDe || d.categoria || d.privacidade || d.playlist || d.idioma;
      if (!algo) return aviso('Preencha pelo menos uma mudança.', true);
      if (!confirm(`Aplicar no YouTube em ${ids.length} vídeos?`)) return;
    }
    $('#evOk').disabled = true;
    try {
      const r = await trabalhar('Salvando no YouTube…', () => pedir('canalVideos', d));
      const ok = r.filter(x => x.ok), mud = ok.filter(x => x.mudou || x.playlist), erros = r.filter(x => !x.ok);
      $('#evRes').innerHTML = `<p>${mud.length} vídeo(s) alterado(s)${ok.length - mud.length ? `, ${ok.length - mud.length} já estavam assim` : ''}${erros.length ? `, <span class="as-ruim">${erros.length} com erro: ${esc(erros[0].erro)}</span>` : ''}.</p>`;
      aviso(erros.length ? 'Terminou com erros.' : 'Salvo no YouTube.', !!erros.length);
      if (!erros.length) { $('#dlgCnVideos').hidden = true; CN_SEL.clear(); }
      lerCanal(true);
    } catch (e) { aviso(e.message, true); } finally { $('#evOk').disabled = false; }
  };
  $('#dlgCnVideos').hidden = false;
}

// ============================================================ 🧭 ASSISTENTE DA CONTA
// Aparece na 1ª vez que a conta abre sem nenhuma rede ligada. Usa os próprios cartões da aba Conexões (mesmos botões);
// "Configurar depois" fecha e não volta sozinho (dá para abrir de novo na janela 👤 Contas ou em 🔌 Conexões).
const AI_REDES = {
  youtube: { nome: '▶ YouTube', txt: 'Números do canal, comentários, envio de Shorts e vídeos longos, manutenção do canal.', cartao: '#ytStatus', ok: () => EST?.yt?.conectado,
    dica: c => `Na tela do Google, escolha a conta dona do canal de <b>${esc(c)}</b> e deixe todas as caixas marcadas.` },
  meta: { nome: '📘 Facebook e 📸 Instagram', txt: 'Página e Instagram ligados a ela: números, comentários, publicar e agendar Reels.', cartao: '#metaStatus', ok: () => EST?.meta?.conectado,
    dica: c => `Entre com o Facebook de quem administra a Página de <b>${esc(c)}</b>. A chave secreta do app é a mesma em todas as contas deste computador.` },
  tiktok: { nome: '🎵 TikTok', txt: 'Perfil e números dos vídeos (só leitura).', cartao: '#ttStatus', ok: () => EST?.tt?.conectado,
    dica: c => `Na janela do TikTok, entre com a conta de <b>${esc(c)}</b>.` },
};
let AI_CARTAO = null, AI_LUGAR = null, AI_TIMER = null;
const algumaRede = () => !!(EST?.yt?.conectado || EST?.meta?.conectado || EST?.tt?.conectado);
function devolverCartao() {
  if (AI_CARTAO && AI_LUGAR) AI_LUGAR.parent.insertBefore(AI_CARTAO, AI_LUGAR.next);
  AI_CARTAO = AI_LUGAR = null; clearInterval(AI_TIMER);
}
function fecharAssistente(como) {
  devolverCartao(); $('#dlgAssist').hidden = true;
  if (como) { PREFS.assistenteConta = como; salvarPrefs(); }
  desenharConexoes(); desenharConexoesMeta?.(); desenharConexoesTt?.();
}
function abrirAssistente(passo = 'inicio', rede) {
  devolverCartao();
  const conta = EST?.conta?.nome || 'esta conta';
  const B = $('#aiBotoes');
  if (passo === 'inicio') {
    $('#aiTitulo').textContent = `🧭 Vamos preparar a conta "${conta}"`;
    $('#aiCorpo').innerHTML = `<p>Para o Clara Mídias trabalhar, ligue <b>pelo menos uma rede</b> desta conta. Escolha por onde começar — dá para ligar as outras depois.</p>
      <div class="ai-redes">${Object.entries(AI_REDES).map(([k, r]) => `<button type="button" class="ai-rede ${r.ok() ? 'feito' : ''}" data-ai="${k}"><b>${r.nome} ${r.ok() ? '✓' : ''}</b><span class="cinza">${r.txt}</span></button>`).join('')}</div>
      <p class="dica">Cada conta tem os próprios acessos, cifrados só neste computador. A senha das redes nunca passa pelo Clara Mídias: o login é na janela da própria rede.</p>`;
    B.innerHTML = algumaRede() ? `<button type="button" id="aiFim" class="pri">Concluir</button>` : `<button type="button" id="aiDepois">Configurar depois</button>`;
    $$('[data-ai]').forEach(b => b.onclick = () => abrirAssistente('rede', b.dataset.ai));
  } else if (passo === 'rede') {
    const r = AI_REDES[rede];
    $('#aiTitulo').textContent = `🧭 ${r.nome} — ${conta}`;
    $('#aiCorpo').innerHTML = `<p>${r.dica(conta)}</p><div id="aiCartao"></div><p id="aiOk" class="status ok" hidden>✓ Ligado! Pode concluir ou ligar outra rede.</p>`;
    AI_CARTAO = $(r.cartao).closest('.cartao');
    AI_LUGAR = { parent: AI_CARTAO.parentNode, next: AI_CARTAO.nextSibling };
    $('#aiCartao').appendChild(AI_CARTAO);
    const conferir = () => { const ok = r.ok(); $('#aiOk').hidden = !ok; $('#aiFim')?.classList.toggle('pri', ok); };
    B.innerHTML = `<button type="button" id="aiVoltar">← Outra rede</button> <button type="button" id="aiDepois">Configurar depois</button> <button type="button" id="aiFim">Concluir</button>`;
    $('#aiVoltar').onclick = () => abrirAssistente('inicio');
    AI_TIMER = setInterval(conferir, 1500); conferir();
  }
  $('#aiDepois') && ($('#aiDepois').onclick = () => {
    fecharAssistente(algumaRede() ? 'feito' : 'depois');
    aviso('Tudo bem — quando quiser, ligue as redes em 🔌 Conexões (ou abra o assistente de novo na janela 👤 Contas).');
  });
  $('#aiFim') && ($('#aiFim').onclick = () => {
    if (!algumaRede() && !confirm('Nenhuma rede ligada ainda. Sair do assistente assim mesmo?')) return;
    fecharAssistente(algumaRede() ? 'feito' : 'depois');
    if (algumaRede()) { aviso('Conta pronta. Coletando os primeiros números…'); coletar(true); }
  });
  $('#dlgAssist').hidden = false;
}
// 1ª abertura da conta: Master, sem rede ligada e sem ter dispensado o assistente
(function esperarAssistente() {
  if (!EST || typeof PREFS === 'undefined' || !$('#splash').hidden || !$('#dlgModo').hidden) return setTimeout(esperarAssistente, 600);
  if (EST.modo === 'master' && !EST.demo && !algumaRede() && !PREFS.assistenteConta) abrirAssistente();
})();
// botão para abrir de novo (janela Contas e aba Conexões)
$('#dlgContas .modal-caixa').insertAdjacentHTML('beforeend', '<div class="botoes" style="justify-content:flex-start"><button type="button" id="aiAbrirContas">🧭 Assistente desta conta</button></div>');
$('#aiAbrirContas').onclick = () => { $('#dlgContas').hidden = true; abrirAssistente(); };
$('section[data-aba="conexoes"] .intro').insertAdjacentHTML('beforeend', '<div class="botoes" style="justify-content:flex-start"><button type="button" id="aiAbrirCx">🧭 Assistente de configuração</button></div>');
$('#aiAbrirCx').onclick = () => abrirAssistente();
// contas que não são a principal: os cartões da nuvem da paróquia não valem
(function cartoesDaNuvem() {
  if (!EST?.conta) return setTimeout(cartoesDaNuvem, 400);
  if (!EST.conta.principal) ['#agStatus', '#pkStatus'].forEach(s => { const c = $(s)?.closest('.cartao'); if (c) c.hidden = true; });
})();
// Esc ou clique fora fecham o assistente: o cartão volta para a aba Conexões
new MutationObserver(() => { if ($('#dlgAssist').hidden) devolverCartao(); }).observe($('#dlgAssist'), { attributes: true, attributeFilter: ['hidden'] });
