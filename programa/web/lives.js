// Clara Mídias — 📺 Lives (0.1.10): título, descrição e tags para agendar as lives do Cast.
// Parte dos roteiros do MiguelAngelus que ainda vão acontecer (lidos da nuvem: data, hora, capela, nome litúrgico e as
// REFERÊNCIAS das leituras). Tudo por regras, sem inteligência artificial de fora. O que a pessoa edita fica guardado
// (PREFS.lives.ed[id]) e volta quando a tela abre de novo.
'use strict';
let ROTS = null;   // { lida, paroquia, lista: [{id, nome, data, hora, local, liturgia, cor, leituras:[{nome, ref}]}] }

const DIAS_LONGOS = ['Domingo', 'Segunda-feira', 'Terça-feira', 'Quarta-feira', 'Quinta-feira', 'Sexta-feira', 'Sábado'];
const CORES_LIT = { branco: '#f4f1e6', vermelho: '#c0392b', verde: '#2e8b57', roxo: '#6c3483', rosa: '#e895b3', preto: '#333' };

function cfgLv() {
  const c = PREFS.lives || (PREFS.lives = { soMissas: true, local: '', ed: {} });
  c.ed = c.ed || {};
  return c;
}
const horaTxt = h => { const [hh, mm] = String(h || '').split(':'); return !hh ? '' : mm && mm !== '00' ? `${+hh}h${mm}` : `${+hh}h`; };
const dataDe = r => new Date(r.data + 'T' + (r.hora || '00:00'));
// "Natal de Nosso Senhor Jesus Cristo — Solenidade" → "Natal de Nosso Senhor Jesus Cristo"
const litCurta = s => String(s || '').replace(/\s*[—–-]\s*(solenidade|festa|memória( facultativa)?)\s*$/i, '').trim();

function tipoDe(r) {
  const n = semAc(r.nome);
  const tipos = [[/celebracao da palavra/, 'Celebração da Palavra'], [/adoracao/, 'Adoração ao Santíssimo'], [/terco/, 'Santo Terço'],
    [/novena/, 'Novena'], [/primeira eucaristia/, 'Missa de Primeira Eucaristia'], [/crisma/, 'Missa de Crisma'],
    [/batizado|batismo/, 'Batizado'], [/casamento|matrimonio/, 'Casamento'], [/missa/, 'Santa Missa']];
  for (const [re, t] of tipos) if (re.test(n)) return t;
  return 'Celebração';
}
const ehMissa = r => /missa/.test(semAc(tipoDe(r)));

// o que o tempo (ou a festa) pede para dizer
function fraseDoDia(r, tipo) {
  const l = semAc(r.liturgia), t = tempoLit(dataDe(r));
  if (/natal/.test(l)) return 'Celebre conosco o nascimento do Salvador. Um feliz e santo Natal a todos!';
  if (/pascoa|ressurreicao/.test(l)) return 'Cristo ressuscitou! Celebre conosco a alegria da Páscoa.';
  if (/pentecostes/.test(l)) return 'Vinde, Espírito Santo! Celebre conosco a festa de Pentecostes.';
  if (/maria|nossa senhora|virgem/.test(l)) return 'Com Maria, Mãe de Jesus e nossa Mãe, celebramos a fé da Igreja.';
  if (/sao jose/.test(l)) return 'Sob a proteção de São José, nosso padroeiro, celebramos juntos.';
  const porTempo = {
    'Advento': 'Tempo de espera e esperança: preparemos o coração para a vinda do Senhor.',
    'Natal': 'No tempo do Natal, celebramos o Deus que se fez um de nós.',
    'Quaresma': 'Tempo de conversão, oração e caridade: caminhemos juntos rumo à Páscoa.',
    'Semana Santa': 'Acompanhe conosco os mistérios da Paixão, Morte e Ressurreição do Senhor.',
    'Páscoa': 'No tempo pascal, celebramos com alegria a vitória de Cristo sobre a morte.',
  };
  return porTempo[t] || (ehMissa(r) ? 'Participe conosco da Santa Missa, mesmo de longe, e una-se à nossa comunidade em oração.'
    : `Participe conosco${tipo ? ' da ' + tipo.charAt(0).toLowerCase() + tipo.slice(1) : ''}, mesmo de longe, e una-se à nossa comunidade em oração.`);
}

function hashTempo(r) {
  const l = semAc(r.liturgia);
  if (/natal/.test(l)) return '#Natal';
  if (/pascoa/.test(l)) return '#Páscoa';
  return HASH_TEMPO[tempoLit(dataDe(r))] || '';
}

function sugerirLive(r) {
  const cfg = cfgLv(), as = cfgAs();
  const paroquia = (as.paroquia || ROTS?.paroquia || 'Paróquia São José Operário').trim();
  const hp = hashDaParoquia(as);
  const cidade = cfg.cidade != null ? cfg.cidade.trim() : (paroquia === PAROQUIA_PADRAO ? 'Ilha do Governador, Rio de Janeiro' : '');
  const tipo = tipoDe(r), d = dataDe(r), lit = litCurta(r.liturgia), missa = ehMissa(r);
  const ddmm = d.toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit' }), h = horaTxt(r.hora);
  const dataLonga = `${DIAS_LONGOS[d.getDay()]}, ${d.toLocaleDateString('pt-BR', { day: 'numeric', month: 'long', year: 'numeric' })}`;
  const ed = cfg.ed[r.id] || {};
  const cel = (ed.cel ?? '').trim();
  const curta = p => p.replace(/^par[óo]quia\s+/i, 'Paróquia ');

  const titulos = [
    [tipo, r.liturgia || null, `${ddmm} ${h}`].filter(Boolean).join(' · '),                           // como o Cast monta
    `🔴 AO VIVO | ${tipo}${lit ? ' – ' + lit : ''} | ${DIAS3[d.getDay()]} ${ddmm}, ${h}`,
    `${tipo}${lit ? ' – ' + lit : ''} | ${r.local ? r.local + ' | ' : ''}${curta(paroquia)}`,
  ].map(t => t.length > 100 ? cortarEm(t, 99) : t);

  const leit = (r.leituras || []).map(x => `${x.nome}: ${x.ref}`);
  const hashs = [missa ? '#SantaMissa' : '#' + tipo.replace(/[^\p{L}\p{N}]/gu, ''), hashTempo(r), hp, missa ? '#MissaAoVivo' : '#AoVivo', '#IgrejaCatólica', '#FéCatólica']
    .filter((x, i, a) => x && a.indexOf(x) === i);
  const desc = [
    `🔴 ${tipo} ao vivo${r.liturgia ? ' — ' + r.liturgia : ''}`,
    `📅 ${dataLonga}, às ${h}`,
    `⛪ ${[r.local, paroquia].filter(Boolean).join(' · ')}${cidade ? ' — ' + cidade : ''}`,
    cel ? `🙏 Celebrante: ${cel}` : '',
    '',
    fraseDoDia(r, tipo),
    '',
    leit.length ? '📖 Liturgia da Palavra\n' + leit.join('\n') : '',
    leit.length ? '' : null,
    '🙏 Deixe nos comentários o seu pedido de oração e de onde você nos acompanha.',
    '🔔 Inscreva-se no canal e ative o sininho para ser avisado das próximas transmissões.',
    '📲 Compartilhe com quem não pode estar presente: um doente, um idoso, alguém que está longe.',
    (cfg.rodape || '').trim() ? '\n' + cfg.rodape.trim() : '',
    '',
    hashs.join(' '),
  ].filter(x => x !== null).join('\n').replace(/\n{3,}/g, '\n\n').trim();

  const evg = (r.leituras || []).find(x => x.nome === 'Evangelho');
  const tagsL = [missa ? 'santa missa' : tipo.toLowerCase(), missa ? 'missa de hoje' : null, missa ? 'missa ao vivo' : 'ao vivo',
    lit ? lit.toLowerCase() : null, /natal/i.test(lit) && missa ? 'missa de natal' : null, missa ? 'missa ' + DIAS_LONGOS[d.getDay()].toLowerCase() : null,
    /natal/i.test(lit) ? 'natal' : tempoLit(d) !== 'Tempo Comum' ? tempoLit(d).toLowerCase() : null, 'evangelho de hoje', 'liturgia do dia', evg ? evg.ref.toLowerCase() : null,
    r.local ? r.local.toLowerCase() : null, paroquia.toLowerCase(), hp.slice(1).toLowerCase(), ...cidade.toLowerCase().split(/,\s*/),
    'igreja católica', missa ? 'missa católica' : 'fé católica', cel ? cel.toLowerCase() : null];
  const tags = []; let tam = 0;
  for (const x of [...new Set(tagsL.filter(Boolean).map(s => s.trim()).filter(Boolean))]) { if (tam + x.length + 2 > 480) break; tags.push(x); tam += x.length + 2; }
  return { titulos, desc, tags: tags.join(', '), tipo };
}

// ------------------------------------------------------------ tela
async function abrirLives(forcar) {
  if (!ROTS) ROTS = await pedir('roteiros').catch(() => null);
  const velho = !ROTS?.lida || Date.now() - new Date(ROTS.lida) > 2 * 3600e3;
  if (forcar || velho) {
    if (!EST?.agenda?.fonte) { desenharLives(); return; }
    try { ROTS = await trabalhar('Lendo os roteiros do MiguelAngelus…', () => pedir('roteirosLer')); enviarProntas(); }
    catch (e) { aviso('Roteiros: ' + e.message, true); }
  }
  desenharLives();
}

function desenharLives() {
  const cfg = cfgLv();
  $('#lvSoMissas').checked = cfg.soMissas !== false;
  if (document.activeElement !== $('#lvCidade')) $('#lvCidade').value = cfg.cidade ?? (((cfgAs().paroquia || PAROQUIA_PADRAO).trim() === PAROQUIA_PADRAO) ? 'Ilha do Governador, Rio de Janeiro' : '');
  if (document.activeElement !== $('#lvRodape')) $('#lvRodape').value = cfg.rodape || '';
  $('#lvLida').textContent = ROTS?.lida ? 'Roteiros lidos ' + haQuanto(ROTS.lida) : '';
  mostrarNuvemLv();
  if (!EST?.agenda?.fonte) {
    $('#lvLista').innerHTML = `<div class="vazio"><p class="grande">📺</p><p>A Secretaria (ou o MiguelAngelus) deste computador não está conectada ao Google Drive.</p>
      <p class="cinza">Os roteiros chegam pela nuvem do MiguelAngelus: conecte a sincronização num desses programas.</p></div>`;
    return;
  }
  const hoje = isoDia(new Date());
  const todos = (ROTS?.lista || []).filter(r => r.data >= hoje && dataDe(r) > Date.now() - 2 * 3600e3);
  const locais = [...new Set(todos.map(r => r.local).filter(Boolean))].sort();
  const sel = $('#lvLocal');
  sel.innerHTML = '<option value="">Todas as capelas</option>' + locais.map(l => `<option ${l === cfg.local ? 'selected' : ''}>${esc(l)}</option>`).join('');
  const lista = todos.filter(r => (cfg.soMissas === false || ehMissa(r)) && (!cfg.local || r.local === cfg.local));
  if (!lista.length) {
    $('#lvLista').innerHTML = `<div class="vazio"><p class="grande">📺</p><p>Nenhum roteiro ${todos.length ? 'com esse filtro' : 'de hoje em diante'}.</p>
      <p class="cinza">Monte os roteiros das próximas celebrações no MiguelAngelus (com a sincronização ligada) e clique em <b>↻ Ler os roteiros</b>.</p></div>`;
    return;
  }
  let dia = '';
  $('#lvLista').innerHTML = lista.map((r, k) => {
    const s = sugerirLive(r), ed = cfg.ed[r.id] || {}, d = dataDe(r);
    const cab = r.data !== dia ? `<h2 class="lv-dia">${DIAS_LONGOS[d.getDay()]}, ${d.toLocaleDateString('pt-BR', { day: '2-digit', month: 'long' })}</h2>` : '';
    dia = r.data;
    const caixa = (rot, txt, linhas, k2, conta) => `<div class="as-campo"><div class="as-rot">${rot} <button type="button" class="as-copiar" data-lv-copiar="${r.id}|${k2}">📋 Copiar</button>
        ${ed[k2] != null ? `<button type="button" class="as-copiar" data-lv-voltar="${r.id}|${k2}" title="Voltar ao texto sugerido">↺ sugerido</button>` : ''}
        ${conta ? `<small class="cinza" data-lv-conta="${r.id}|${k2}"></small>` : ''}</div>
      <textarea rows="${linhas}" spellcheck="false" data-lv-ed="${r.id}|${k2}">${esc(ed[k2] ?? txt)}</textarea></div>`;
    const cor = CORES_LIT[semAc(r.cor)] || '';
    return `${cab}<details class="bloco lv-card" ${k < 3 ? 'open' : ''}>
      <summary><b>${esc(horaTxt(r.hora))}</b> · ${esc(s.tipo)}${r.local ? ' · ' + esc(r.local) : ''}
        ${r.liturgia ? `<span class="cinza"> — ${cor ? `<i class="lv-cor" style="background:${cor}"></i>` : ''}${esc(r.liturgia)}</span>` : ''}</summary>
      <div class="filtros"><label>Celebrante <input data-lv-cel="${r.id}" value="${esc(ed.cel || '')}" placeholder="ex.: Pe. Laurindo" style="width:200px"></label>
        <span class="cinza">${(r.leituras || []).length ? '📖 ' + esc(r.leituras.map(x => x.ref).join(' · ')) : 'sem leituras no roteiro'}</span></div>
      <div class="as-rot">Títulos sugeridos (✔ para usar)</div>
      ${s.titulos.map(t => `<div class="as-titulo"><button type="button" class="as-copiar" data-lv-usar="${r.id}" data-t="${esc(t)}" title="Usar este título">✔</button> <span>${esc(t)}</span> <small class="cinza">${t.length}</small> <button type="button" class="as-copiar" data-lv-texto="${esc(t)}">📋</button></div>`).join('')}
      <div class="as-campo"><div class="as-rot">Título que vai usar <button type="button" class="as-copiar" data-lv-copiar="${r.id}|tit">📋 Copiar</button> <small class="cinza" data-lv-conta="${r.id}|tit"></small></div>
        <input type="text" data-lv-ed="${r.id}|tit" value="${esc(ed.tit ?? s.titulos[0])}"></div>
      <div class="as-duas">${caixa('Descrição', s.desc, 16, 'desc', true)}${caixa('Tags (campo "Tags" do YouTube, separadas por vírgula)', s.tags, 16, 'tags', true)}</div>
    </details>`;
  }).join('');
  const valor = (id, k2) => $(`[data-lv-ed="${id}|${k2}"]`)?.value || '';
  const contar = () => $$('[data-lv-conta]').forEach(el => {
    const [id, k2] = el.dataset.lvConta.split('|'), v = valor(id, k2);
    const lim = k2 === 'tit' ? 100 : k2 === 'tags' ? 500 : 5000, n = k2 === 'tags' ? v.length : v.length;
    el.textContent = `${n}/${lim}`; el.classList.toggle('as-ruim', n > lim);
  });
  contar();
  $$('#lvLista [data-lv-copiar]').forEach(b => b.onclick = () => { const [id, k2] = b.dataset.lvCopiar.split('|'); copiar(valor(id, k2)); });
  $$('#lvLista [data-lv-texto]').forEach(b => b.onclick = () => copiar(b.dataset.lvTexto));
  $$('#lvLista [data-lv-ed]').forEach(t => t.oninput = () => {
    const [id, k2] = t.dataset.lvEd.split('|'); (cfg.ed[id] = cfg.ed[id] || {})[k2] = t.value; contar(); salvarLvLogo();
  });
  $$('#lvLista [data-lv-voltar]').forEach(b => b.onclick = () => { const [id, k2] = b.dataset.lvVoltar.split('|'); if (cfg.ed[id]) delete cfg.ed[id][k2]; desenharLives(); salvarLvLogo(); });
  $$('#lvLista [data-lv-usar]').forEach(b => b.onclick = () => { (cfg.ed[b.dataset.lvUsar] = cfg.ed[b.dataset.lvUsar] || {}).tit = b.dataset.t; desenharLives(); salvarLvLogo(); });
  $$('#lvLista [data-lv-cel]').forEach(t => t.onchange = () => { (cfg.ed[t.dataset.lvCel] = cfg.ed[t.dataset.lvCel] || {}).cel = t.value; desenharLives(); salvarLvLogo(); });
}
let lvTimer = 0;
function salvarLvLogo() { clearTimeout(lvTimer); lvTimer = setTimeout(() => { salvarPrefs(); enviarProntas(); }, 1500); }

// os textos de TODAS as celebrações de hoje em diante (com o que foi editado) vão para a nuvem: o Cast importa
let LV_NUVEM = null;
async function enviarProntas() {
  if (!ROTS?.lista || !EST?.agenda?.fonte) return;
  const cfg = cfgLv(), hoje = isoDia(new Date());
  const lista = ROTS.lista.filter(r => r.data >= hoje).map(r => {
    const s = sugerirLive(r), ed = cfg.ed[r.id] || {};
    return { data: r.data, hora: r.hora || '', local: r.local || '', titulo: ed.tit ?? s.titulos[0], descricao: ed.desc ?? s.desc, tags: ed.tags ?? s.tags };
  });
  try { LV_NUVEM = await pedir('livesProntas', { lista }); } catch (e) { LV_NUVEM = { erro: e.message }; }
  mostrarNuvemLv();
}
function mostrarNuvemLv() {
  const el = $('#lvNuvem'); if (!el) return;
  el.innerHTML = !LV_NUVEM ? '' : LV_NUVEM.erro ? `<span class="as-ruim">⚠ Não foi para a nuvem: ${esc(LV_NUVEM.erro)}</span>`
    : LV_NUVEM.enviado ? `☁ Prontos na nuvem para o Cast (${new Date(LV_NUVEM.enviado).toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })})` : '';
}

// limpa o que foi editado em roteiros que já passaram (não cresce para sempre)
function limparLives() {
  const cfg = cfgLv(), vivos = new Set((ROTS?.lista || []).filter(r => r.data >= isoDia(new Date(Date.now() - 7 * 864e5))).map(r => r.id));
  for (const id of Object.keys(cfg.ed)) if (ROTS?.lista && !vivos.has(id)) delete cfg.ed[id];
}

$('#lvLer').onclick = () => abrirLives(true);
$('#lvSoMissas').onchange = () => { cfgLv().soMissas = $('#lvSoMissas').checked; desenharLives(); salvarLvLogo(); };
$('#lvLocal').onchange = () => { cfgLv().local = $('#lvLocal').value; desenharLives(); salvarLvLogo(); };
$('#lvCidade').onchange = () => { cfgLv().cidade = $('#lvCidade').value; desenharLives(); salvarLvLogo(); };
$('#lvRodape').onchange = () => { cfgLv().rodape = $('#lvRodape').value; limparLives(); desenharLives(); salvarLvLogo(); };
