// ------------------------------------------------------------ relatório (HTML auto-contido e PDF)
// Monta uma página só, com CSS, gráficos (SVG) e imagens embutidos — abre em qualquer navegador, sem internet.
// O PDF é essa mesma página impressa pelo programa (A4).

const R_REDES = { youtube: 'YouTube', facebook: 'Facebook', instagram: 'Instagram' };
const iso = d => { const x = new Date(d); return `${x.getFullYear()}-${String(x.getMonth() + 1).padStart(2, '0')}-${String(x.getDate()).padStart(2, '0')}`; };
const dataBr = s => new Date(s + 'T12:00').toLocaleDateString('pt-BR');

function relPreset() {
  const v = $('#rPreset').value, hoje = new Date();
  let de, ate = new Date(hoje);
  if (v === 'mes') { de = new Date(hoje.getFullYear(), hoje.getMonth() - 1, 1); ate = new Date(hoje.getFullYear(), hoje.getMonth(), 0); }
  else if (v === 'este') { de = new Date(hoje.getFullYear(), hoje.getMonth(), 1); }
  else if (v !== 'livre') { de = new Date(hoje); de.setDate(de.getDate() - (+v - 1)); }
  if (de) { $('#rDe').value = iso(de); $('#rAte').value = iso(ate); }
}
function abrirRelatorio() {
  const tem = { youtube: !!YT?.canal?.id, facebook: !!META?.fb?.conta?.id, instagram: !!META?.ig?.conta?.id };
  if (!tem.youtube && !tem.facebook && !tem.instagram) { aviso('Ainda não há números para o relatório — colete primeiro.', true); return; }
  $('#rRedes').innerHTML = Object.entries(R_REDES).map(([k, n]) => `<label class="chk${tem[k] ? '' : ' apagado'}"><input type="checkbox" value="${k}" ${tem[k] ? 'checked' : 'disabled'}> ${n}${tem[k] ? '' : ' <small>(sem dados)</small>'}</label>`).join('');
  if (!$('#rDe').value) relPreset();
  $('#relatorio').hidden = false;
}
$('#btnRelatorio').onclick = abrirRelatorio;
$('#rPreset').onchange = relPreset;
['#rDe', '#rAte'].forEach(s => $(s).onchange = () => $('#rPreset').value = 'livre');
$('#rHtml').onclick = () => gerarRelatorio(false);
$('#rPdf').onclick = () => gerarRelatorio(true);

function relTipo() {
  const intel = $('#rTipo').value === 'intel';
  $$('.so-numeros').forEach(e => e.hidden = intel);
  $$('.so-intel').forEach(e => e.hidden = !intel);
}
$('#rTipo').onchange = relTipo;

async function gerarRelatorio(pdf) {
  if ($('#rTipo').value === 'intel') return gerarIntel(pdf);
  const de = $('#rDe').value, ate = $('#rAte').value;
  if (!de || !ate || de > ate) { aviso('Escolha um período válido (data inicial antes da final).', true); return; }
  const redes = $$('#rRedes input:checked').map(i => i.value);
  if (!redes.length) { aviso('Marque pelo menos uma rede.', true); return; }
  try {
    const caminho = await trabalhar(pdf ? 'Montando o PDF…' : 'Montando o relatório…', async () => {
      const html = await montarRelatorio(de, ate, redes, $('#rMini').checked);
      return pedir('relatorioSalvar', { html, pdf, nome: `Relatorio Clara Midias ${de} a ${ate}` });
    });
    if (caminho) { $('#relatorio').hidden = true; aviso('Relatório salvo: ' + caminho); }
  } catch (e) { aviso(e.message, true); }
}

// ---------- utilidades do relatório
function noPeriodo(d, de, ate) { const s = iso(d); return s >= de && s <= ate; }
function diasEntre(de, ate) { return Math.round((new Date(ate + 'T12:00') - new Date(de + 'T12:00')) / 864e5) + 1; }
function antes(de, ate) { const n = diasEntre(de, ate), a = new Date(de + 'T12:00'); a.setDate(a.getDate() - 1); const b = new Date(a); b.setDate(b.getDate() - n + 1); return [iso(b), iso(a)]; }
function cobre(dias, de, ate) { return dias.length && dias[0].dia <= de && dias[dias.length - 1].dia >= ate; }
function somaDias(dias, de, ate, f) { return dias.filter(d => d.dia >= de && d.dia <= ate).reduce((a, d) => a + (f(d) || 0), 0); }
function varTxt(atual, ant) {
  if (ant == null || !ant) return '';
  const p = (atual - ant) / Math.abs(ant) * 100;
  return `<span class="${p >= 0 ? 'sobe' : 'desce'}">${p >= 0 ? '▲' : '▼'} ${Math.abs(p).toLocaleString('pt-BR', { maximumFractionDigits: 0 })}%</span> vs. período anterior`;
}
function cartao(rot, n, sub) { return `<div class="card"><div class="rot">${rot}</div><div class="num">${n}</div><div class="sub">${sub || ''}</div></div>`; }
function svgDias(lista, unidade) {
  if (lista.length < 2) return '<p class="cinza">Sem números dia a dia para este período (as redes guardam até 90 dias).</p>';
  const W = 760, H = 200, m = { l: 46, r: 6, t: 8, b: 22 };
  const max = Math.max(1, ...lista.map(d => d.v)), bw = (W - m.l - m.r) / lista.length;
  const y = v => H - m.b - v / max * (H - m.t - m.b);
  let s = `<svg viewBox="0 0 ${W} ${H}" width="100%" xmlns="http://www.w3.org/2000/svg">`;
  for (const f of [0, .5, 1]) s += `<line x1="${m.l}" x2="${W - m.r}" y1="${y(max * f)}" y2="${y(max * f)}" class="grade"/><text x="${m.l - 6}" y="${y(max * f) + 4}" text-anchor="end">${curto(max * f)}</text>`;
  const rotulos = Math.max(1, Math.ceil(lista.length / 8));
  lista.forEach((d, i) => {
    const dt = new Date(d.dia + 'T12:00');
    s += `<rect class="barra${dt.getDay() === 0 ? ' dom' : ''}" x="${m.l + i * bw + .5}" y="${y(d.v)}" width="${Math.max(1, bw - 1)}" height="${H - m.b - y(d.v)}"><title>${dt.toLocaleDateString('pt-BR')}: ${num(d.v)} ${unidade}</title></rect>`;
    if (i % rotulos === 0) s += `<text x="${m.l + i * bw + bw / 2}" y="${H - 6}" text-anchor="middle">${dt.toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit' })}</text>`;
  });
  if (lista.length >= 10) {
    const pts = []; lista.forEach((d, i) => { if (i >= 6) pts.push(`${m.l + i * bw + bw / 2},${y(media(lista.slice(i - 6, i + 1).map(x => x.v)))}`); });
    s += `<polyline class="linha" points="${pts.join(' ')}"/>`;
  }
  return s + `</svg><p class="nota">Barras = ${unidade} por dia (mais escuras = domingos)${lista.length >= 10 ? '; linha = média de 7 dias' : ''}.</p>`;
}
// sugestões: reaproveita a aba Inteligência (últimos 6 meses) sem mexer no que a pessoa deixou escolhido
function sugestoesDe(rede) {
  const r0 = $('#iRede').value, p0 = $('#iPeriodo').value;
  $('#iRede').value = rede; $('#iPeriodo').value = '180';
  let html = '';
  try { desenharInteligencia(); const ul = $('#iSugestoes ul.sugestoes'); html = ul ? ul.outerHTML : ''; } catch { }
  $('#iRede').value = r0; $('#iPeriodo').value = p0;
  if (!$('section[data-aba="inteligencia"]').hidden) desenharInteligencia();
  return html;
}
// (0.1.6) comentários do período, só em totais (sem nomes nem textos: o relatório circula pela equipe — LGPD).
// Vêm da caixa 💬 Comentários (últimos 60 dias até a última leitura); "resolvido" à mão conta como atendido.
function secaoComentarios(rede, de, ate) {
  if (!COMENT?.lida) return '<p class="cinza">Os comentários ainda não foram lidos (aba 💬 Comentários › Ler comentários).</p>';
  const aviso = (COMENT.avisos || []).find(a => a.startsWith(R_REDES[rede] + ':'));
  const l = (COMENT.itens || []).filter(c => c.rede === rede && c.tipo === 'comentario' && noPeriodo(c.data, de, ate));
  const lida = new Date(COMENT.lida), inicio = new Date(lida.getTime() - 60 * 864e5);
  const parcial = new Date(de + 'T00:00') < inicio;
  const rodape = `<p class="nota">Comentários de outras pessoas nas publicações da paróquia, lidos em ${lida.toLocaleDateString('pt-BR')} às ${lida.toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })}${parcial ? ` — a leitura cobre só os últimos 60 dias (desde ${inicio.toLocaleDateString('pt-BR')}), então o começo do período ficou de fora` : ''}. "Respondidos" = a paróquia respondeu na própria rede ou marcou como resolvido no Clara Mídias.</p>`;
  if (aviso && !l.length) return `<p class="cinza">⚠ ${esc(aviso)}</p>`;
  if (!l.length) return '<p class="cinza">Nenhum comentário no período.</p>' + rodape;
  const res = resolvidos();
  const ok = c => c.respondido === true || res.has(c.id);
  const resp = l.filter(ok).length, sem = l.length - resp;
  const pct = Math.round(resp / l.length * 100);
  const g = {}; l.forEach(c => { const k = c.postId || '?'; (g[k] = g[k] || { tit: c.postTitulo, n: 0, sem: 0 }); g[k].n++; if (!ok(c)) g[k].sem++; });
  const top = Object.values(g).sort((a, b) => b.n - a.n).slice(0, 5);
  const corta = s => { s = (s || '').replace(/\s+/g, ' ').trim(); return s.length > 90 ? s.slice(0, 88) + '…' : s; };
  return `<div class="cards">
    ${cartao('Comentários recebidos', num(l.length), 'no período')}
    ${cartao('Respondidos', num(resp), `${pct}% do total`)}
    ${cartao('Sem resposta', num(sem), sem ? 'ver a aba 💬 Comentários' : 'tudo em dia ✔')}
  </div>
  <table class="t" style="margin-top:10px"><tr><th>Publicações com mais comentários</th><th class="n">Comentários</th><th class="n">Sem resposta</th></tr>
  ${top.map(p => `<tr${p.sem ? ' class="pend"' : ''}><td class="txt">${esc(corta(p.tit)) || '<span class="cinza">(sem texto)</span>'}</td><td class="n">${num(p.n)}</td><td class="n">${p.sem ? '<b>' + num(p.sem) + '</b>' : '✔'}</td></tr>`).join('')}</table>
  ${(() => { const outras = Object.values(g).filter(p => p.sem && !top.includes(p)); return outras.length ? `<p class="cinza">Outras publicações com comentário sem resposta: ${outras.map(p => esc(corta(p.tit).slice(0, 40)) + ' (' + p.sem + ')').join(' · ')}</p>` : ''; })()}
  ${aviso ? `<p class="cinza">⚠ ${esc(aviso)}</p>` : ''}${rodape}`;
}
// (0.1.6) id da publicação → quantos comentários dela ainda estão sem resposta (para marcar nas tabelas)
function semRespostaPorPost(rede) {
  const res = resolvidos(), m = {};
  (COMENT?.itens || []).forEach(c => { if (c.rede === rede && c.tipo === 'comentario' && c.respondido === false && !res.has(c.id)) m[c.postId] = (m[c.postId] || 0) + 1; });
  return m;
}
const seloSem = n => n ? ` <span class="semresp">💬 ${n} sem resposta</span>` : '';
async function dataUrlDe(caminho) {
  try { const b = await (await fetch(caminho)).blob(); return await new Promise(r => { const f = new FileReader(); f.onload = () => r(f.result); f.readAsDataURL(b); }); } catch { return ''; }
}

// ---------- montagem
async function montarRelatorio(de, ate, redes, comMini) {
  const [ade, aate] = antes(de, ate);
  const secoes = [], resumo = [], imgs = new Set();
  const top = n => n;

  if (redes.includes('youtube') && YT?.canal?.id) {
    const c = YT.canal, dias = YT.dias || [];
    const posts = YT.videos.filter(v => noPeriodo(v.publicado, de, ate) && (!v.privacidade || v.privacidade === 'public'));
    const temDias = cobre(dias, de, ate) || dias.some(d => d.dia >= de && d.dia <= ate);
    const views = somaDias(dias, de, ate, d => d.views), min = somaDias(dias, de, ate, d => d.minutos), insc = somaDias(dias, de, ate, d => d.ganhos - d.perdidos);
    const ant = cobre(dias, ade, aate) ? { views: somaDias(dias, ade, aate, d => d.views), min: somaDias(dias, ade, aate, d => d.minutos) } : null;
    const inter = posts.reduce((a, v) => a + (v.curtidas || 0) + (v.comentarios || 0) + (v.aCompartilhamentos || 0), 0);
    const melhores = [...posts].sort((a, b) => b.views - a.views).slice(0, 10);
    const semYt = semRespostaPorPost('youtube');
    imgs.add(c.foto); if (comMini) melhores.forEach(v => imgs.add(v.miniatura));
    const porTipo = ['live', 'video', 'short'].map(t => { const l = posts.filter(v => v.tipo === t); return l.length ? { t, n: l.length, soma: l.reduce((a, v) => a + v.views, 0), med: mediana(l.map(v => v.views)) } : null; }).filter(Boolean);
    resumo.push(['youtube', c.inscritosOcultos ? '—' : num(c.inscritos), posts.length, temDias ? num(views) : '—', '—', num(inter)]);
    secoes.push({
      rede: 'youtube', foto: c.foto, nome: c.titulo, sub: `Canal no YouTube · ${num(c.videos)} vídeos · ${curto(c.visualizacoes)} visualizações desde ${new Date(c.criado).getFullYear()}`,
      cards: [
        cartao('Inscritos', c.inscritosOcultos ? '—' : num(c.inscritos), temDias ? `${insc >= 0 ? '+' : ''}${num(insc)} no período` : ''),
        cartao('Visualizações no período', temDias ? num(views) : '—', ant ? varTxt(views, ant.views) : ''),
        cartao('Horas assistidas', temDias ? num(min / 60) : '—', ant ? varTxt(min, ant.min) : ''),
        cartao('Publicações no período', num(posts.length), porTipo.map(p => `${p.n} ${NOME_TIPOS[p.t].toLowerCase()}`).join(' · ')),
      ],
      graf: svgDias(dias.filter(d => d.dia >= de && d.dia <= ate).map(d => ({ dia: d.dia, v: d.views })), 'visualizações'), grafTit: 'Visualizações por dia',
      tipos: porTipo.length ? `<table class="t"><tr><th>Tipo</th><th class="n">Publicações</th><th class="n">Visualizações (soma)</th><th class="n">Mediana</th></tr>${porTipo.map(p => `<tr><td>${NOME_TIPOS[p.t]}</td><td class="n">${p.n}</td><td class="n">${num(p.soma)}</td><td class="n">${num(p.med)}</td></tr>`).join('')}</table>` : '',
      melhores: melhores.map(v => ({ img: v.miniatura, texto: v.titulo, sem: semYt[v.id] || 0, tipo: NOME_TIPO[v.tipo], data: v.publicado, nums: [['Visualiz.', v.views], ['Curtidas', v.curtidas], ['Coment.', v.comentarios], ['% assistido', v.temAnalytics ? Math.round(v.aPctMedio) + '%' : '—']] })),
      melhoresTit: 'Publicações do período com mais visualizações',
      sug: sugestoesDe('youtube'), marc: null, coment: secaoComentarios('youtube', de, ate),
    });
  }

  for (const rede of ['facebook', 'instagram']) {
    const d = rede === 'facebook' ? META?.fb : META?.ig;
    if (!redes.includes(rede) || !d?.conta?.id) continue;
    const c = d.conta, dias = d.dias || [];
    const palavra = palavraAlc(d);
    const posts = d.posts.filter(p => noPeriodo(p.publicado, de, ate));
    // (0.1.3) as duas medidas lado a lado: visualizações (vezes que o conteúdo apareceu) e alcance (contas diferentes)
    const tem = k => dias.some(x => x.dia >= de && x.dia <= ate && x[k] != null);
    const temViews = tem('views'), temAlc = tem('alcance');
    const campoDia = temViews ? 'views' : 'alcance';
    const temDias = temViews || temAlc;
    const views = temViews ? somaDias(dias, de, ate, x => x.views) : null, alc = temAlc ? somaDias(dias, de, ate, x => x.alcance) : null;
    const antOk = cobre(dias, ade, aate);
    const viewsAnt = antOk && temViews ? somaDias(dias, ade, aate, x => x.views) : null, altAnt = antOk && temAlc ? somaDias(dias, ade, aate, x => x.alcance) : null;
    const seg = dias.some(x => x.seguidores != null && x.dia >= de && x.dia <= ate) ? somaDias(dias, de, ate, x => x.seguidores) : null;
    const inter = posts.reduce((a, p) => a + interacoes(p), 0);
    const semMeta = semRespostaPorPost(rede);
    const melhores = [...posts].filter(p => alcanceDe(p) != null).sort((a, b) => alcanceDe(b) - alcanceDe(a)).slice(0, 10);
    imgs.add(c.foto); if (comMini) melhores.forEach(p => imgs.add(p.miniatura));
    const g = {}; posts.forEach(p => (g[p.tipo] = g[p.tipo] || []).push(p));
    const porTipo = Object.entries(g).map(([t, l]) => ({ t, n: l.length, med: mediana(l.map(alcanceDe).filter(v => v != null)), tx: media(l.map(taxa).filter(v => v != null)) })).sort((a, b) => b.med - a.med);
    const marc = (d.marcacoes || []).filter(m => noPeriodo(m.data, de, ate));
    const nomeConta = rede === 'instagram' ? '@' + c.usuario : c.nome;
    resumo.push([rede, num(c.seguidores), posts.length, views != null ? num(views) : '—', alc != null ? num(alc) : '—', num(inter)]);
    secoes.push({
      rede, foto: c.foto, nome: nomeConta, sub: rede === 'instagram' ? `${c.nome} · ${num(c.posts)} publicações no perfil` : 'Página no Facebook',
      cards: [
        cartao('Seguidores', num(c.seguidores), seg != null ? `+${num(seg)} no período` : ''),
        cartao('Visualizações no período', views != null ? num(views) : '—', viewsAnt != null ? varTxt(views, viewsAnt) : 'vezes que o conteúdo foi visto'),
        cartao('Alcance (soma dos dias)', alc != null ? num(alc) : '—', altAnt != null ? varTxt(alc, altAnt) : 'contas diferentes por dia, somadas'),
        cartao('Publicações no período', num(posts.length), porTipo.map(p => `${p.n} ${(TIPOS_META_PL[p.t] || p.t).toLowerCase()}`).join(' · ')),
        cartao('Interações', num(inter), 'curtidas, comentários, compart. e salvos'),
      ],
      graf: svgDias(dias.filter(x => x.dia >= de && x.dia <= ate && x[campoDia] != null).map(x => ({ dia: x.dia, v: x[campoDia] })), campoDia === 'alcance' ? 'contas alcançadas' : 'visualizações'),
      grafTit: (campoDia === 'alcance' ? 'Alcance' : 'Visualizações') + ' por dia',
      tipos: porTipo.length ? `<table class="t"><tr><th>Tipo</th><th class="n">Publicações</th><th class="n">Mediana de ${palavra}</th><th class="n">Engajamento médio</th></tr>${porTipo.map(p => `<tr><td>${TIPOS_META_PL[p.t] || p.t}</td><td class="n">${p.n}</td><td class="n">${num(p.med)}</td><td class="n">${p.tx ? p.tx.toLocaleString('pt-BR', { maximumFractionDigits: 1 }) + '%' : '—'}</td></tr>`).join('')}</table>` : '',
      melhores: melhores.map(p => ({ img: p.miniatura, texto: p.texto || '(sem texto)', sem: semMeta[p.id] || 0, tipo: TIPOS_META[p.tipo] || p.tipo, data: p.publicado,
        nums: [['Visualiz.', p.views ?? '—'], ['Alcance', p.alcance ?? '—'], ['Curtidas', p.curtidas], ['Coment.', p.comentarios], ['Compart.', p.compart], ['Engaj.', taxa(p) == null ? '—' : taxa(p).toLocaleString('pt-BR', { maximumFractionDigits: 1 }) + '%']] })),
      melhoresTit: `Publicações do período com mais ${palavra}`,
      sug: sugestoesDe(rede), coment: secaoComentarios(rede, de, ate),
      marc: { n: marc.length, lista: marc.slice(0, 8) },
    });
  }
  if (!secoes.length) throw new Error('as redes marcadas não têm números');

  // imagens embutidas
  const mapa = imgs.size ? await pedir('imagens', { urls: [...imgs].filter(Boolean), lado: 220 }) : {};
  const im = u => (u && mapa[u]) ? `<img src="${mapa[u]}" alt="">` : '<span class="semimg"></span>';
  const icone = await dataUrlDe('icone.png');
  const agora = new Date();

  const corpo = secoes.map(s => `
  <section class="rede ${s.rede}">
    <div class="rede-topo">${s.foto && mapa[s.foto] ? `<img class="foto" src="${mapa[s.foto]}" alt="">` : ''}
      <div><div class="selo-rede">${R_REDES[s.rede]}</div><h2>${esc(s.nome)}</h2><div class="cinza">${esc(s.sub)}</div></div></div>
    <div class="cards">${s.cards.join('')}</div>
    <h3>${s.grafTit}</h3>${s.graf}
    ${s.tipos ? `<h3>Por tipo de publicação</h3>${s.tipos}` : ''}
    <h3>${s.melhoresTit}</h3>
    ${s.melhores.length ? `<table class="t top">${s.melhores.map((p, i) => `<tr><td class="pos">${i + 1}</td><td class="mini">${comMini ? im(p.img) : ''}</td>
      <td class="txt"><div class="tit">${esc(p.texto)}</div><div class="cinza">${p.tipo} · ${new Date(p.data).toLocaleDateString('pt-BR')}${seloSem(p.sem)}</div></td>
      ${p.nums.map(([r, v]) => `<td class="n"><small>${r}</small>${typeof v === 'number' ? num(v) : esc(v ?? '—')}</td>`).join('')}</tr>`).join('')}</table>`
      : '<p class="cinza">Nenhuma publicação neste período.</p>'}
    ${s.coment ? `<h3>💬 Comentários</h3>${s.coment}` : ''}
    ${s.marc ? `<h3>Quem marcou a paróquia</h3>${s.marc.n ? `<p>${s.marc.n} ${s.marc.n === 1 ? 'publicação marcou' : 'publicações marcaram'} a paróquia no período.</p>
      <table class="t">${s.marc.lista.map(m => `<tr><td class="quem">${esc(m.quem)}</td><td class="txt">${esc(m.texto) || '<span class="cinza">(sem texto)</span>'}</td><td class="n">${new Date(m.data).toLocaleDateString('pt-BR')}</td></tr>`).join('')}</table>` : '<p class="cinza">Nenhuma marcação no período.</p>'}` : ''}
    ${s.sug ? `<div class="sug"><h3>💡 O que tem funcionado (últimos 6 meses)</h3>${s.sug}</div>` : ''}
  </section>`).join('');

  return `<!DOCTYPE html>
<html lang="pt-BR"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Relatório das redes sociais — ${dataBr(de)} a ${dataBr(ate)}</title>
<style>${CSS_RELATORIO}</style></head><body>
<header class="capa">
  ${icone ? `<img class="logo" src="${icone}" alt="">` : ''}
  <div><div class="marca">Clara Mídias</div><h1>Relatório das redes sociais</h1>
  <div class="periodo">${dataBr(de)} a ${dataBr(ate)} <span>(${diasEntre(de, ate)} dias)</span></div>
  <div class="cinza">Paróquia São José Operário · PASCOM · gerado em ${agora.toLocaleDateString('pt-BR')} às ${agora.toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })}</div></div>
</header>
<section class="resumo"><h2>Resumo do período</h2>
<table class="t"><tr><th>Rede</th><th class="n">Seguidores / inscritos</th><th class="n">Publicações</th><th class="n">Visualizações</th><th class="n">Alcance</th><th class="n">Interações</th></tr>
${resumo.map(r => `<tr><td><span class="bola ${r[0]}"></span>${R_REDES[r[0]]}</td><td class="n">${r[1]}</td><td class="n">${num(r[2])}</td><td class="n">${r[3]}</td><td class="n">${r[4]}</td><td class="n">${r[5]}</td></tr>`).join('')}</table>
<p class="nota">Seguidores = total hoje. <b>Visualizações</b> = quantas vezes o conteúdo foi visto (a mesma pessoa pode contar várias vezes); é a medida que as três redes têm em comum e a que o app do Instagram mostra em destaque. <b>Alcance</b> = contas diferentes que viram, contadas dia a dia e somadas (quem volta em outro dia conta de novo); o YouTube não informa alcance. Os dois são somas dos números dia a dia do período (as redes guardam até 90 dias para trás). Interações = curtidas, comentários, compartilhamentos e salvos das publicações feitas no período (acumulados até a data do relatório).</p>
</section>
${corpo}
<footer>Números das próprias redes (YouTube Analytics e Meta), coletados pelo Clara Mídias ${esc(EST?.versao || '')}. Medianas, engajamento e sugestões são cálculos do Clara Mídias.</footer>
</body></html>`;
}

const CSS_RELATORIO = `
*{box-sizing:border-box} body{font-family:"Segoe UI",system-ui,sans-serif;color:#1d2433;margin:0 auto;max-width:860px;padding:28px 30px;background:#fff;font-size:13.5px;line-height:1.45;-webkit-print-color-adjust:exact;print-color-adjust:exact}
h1{font-size:26px;margin:2px 0 4px} h2{font-size:19px;margin:0 0 4px} h3{font-size:15px;margin:22px 0 8px;color:#22466e}
.cinza{color:#6b7385} .nota{color:#6b7385;font-size:11.5px;margin:6px 0 0}
.capa{display:flex;gap:18px;align-items:center;padding:20px 22px;border-radius:14px;background:linear-gradient(135deg,#e8f4ff,#cfe6fb);border:1px solid #b6d6f2;margin-bottom:22px}
.capa .logo{width:76px;height:76px;border-radius:16px} .marca{font-weight:700;color:#2f6fae;letter-spacing:.5px}
.periodo{font-size:16px;font-weight:600} .periodo span{font-weight:400;color:#6b7385}
section{margin-bottom:26px} section.rede{break-before:page;page-break-before:always}
.rede-topo{display:flex;gap:14px;align-items:center;border-bottom:3px solid #c9def3;padding-bottom:10px;margin-bottom:14px}
.rede.youtube .rede-topo{border-color:#f3b3b3} .rede.facebook .rede-topo{border-color:#b3c8f3} .rede.instagram .rede-topo{border-color:#e7b3ea}
.rede-topo .foto{width:56px;height:56px;border-radius:50%;object-fit:cover}
.selo-rede{font-size:11px;font-weight:700;text-transform:uppercase;letter-spacing:1px;color:#6b7385}
.cards{display:grid;grid-template-columns:repeat(auto-fit,minmax(130px,1fr));gap:10px}
.card{border:1px solid #dfe6f0;border-radius:10px;padding:10px 12px;background:#f8fbff;break-inside:avoid}
.card .rot{font-size:11.5px;color:#6b7385} .card .num{font-size:22px;font-weight:700} .card .sub{font-size:11.5px;color:#4b5468}
.sobe{color:#1d8a4c;font-weight:600} .desce{color:#c0392b;font-weight:600}
.semresp{display:inline-block;margin-left:6px;padding:0 7px;border-radius:9px;background:#fff1d6;color:#9a5a00;font-weight:600;font-size:11px} .t tr.pend td{background:#fff8ea}
svg{display:block;margin-top:4px} svg text{font-size:10px;fill:#7a8396;font-family:inherit} svg .grade{stroke:#e8edf4}
svg .barra{fill:#9ec4ea} svg .barra.dom{fill:#4f8fd0} svg .linha{fill:none;stroke:#e39b1f;stroke-width:2}
.t{width:100%;border-collapse:collapse} .t th{text-align:left;font-size:11.5px;color:#6b7385;font-weight:600;border-bottom:1px solid #dfe6f0;padding:5px 6px}
.t th.n{text-align:right} .t td{border-bottom:1px solid #eef2f7;padding:6px;vertical-align:middle} .t tr{break-inside:avoid} .n{text-align:right;white-space:nowrap}
.top td.n small{display:block;font-size:10px;color:#8a93a5} .top .pos{font-weight:700;color:#2f6fae;width:22px}
.top .mini{width:80px} .top .mini img{width:76px;height:50px;object-fit:cover;border-radius:5px;display:block} .semimg{display:block;width:76px;height:50px;border-radius:5px;background:#eef2f7}
.top .txt .tit{display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden}
.quem{white-space:nowrap;font-weight:600}
.bola{display:inline-block;width:9px;height:9px;border-radius:50%;margin-right:6px;vertical-align:middle}
.bola.youtube{background:#e33} .bola.facebook{background:#3b6fe0} .bola.instagram{background:#d33fd6}
.sug{background:#f2f8ff;border:1px solid #cfe2f6;border-radius:10px;padding:4px 16px 10px;margin-top:18px;break-inside:avoid}
.sug ul{margin:6px 0;padding-left:20px} .sug li{margin:4px 0}
footer{margin-top:30px;border-top:1px solid #dfe6f0;padding-top:10px;font-size:11px;color:#8a93a5}
@media print{body{padding:0;max-width:none}}
@media (max-width:700px){.cards{grid-template-columns:repeat(2,1fr)}}
`;

// ---------- relatório da Inteligência (o que tem funcionado em cada rede)
async function gerarIntel(pdf) {
  const redes = $$('#rRedes input:checked').map(i => i.value);
  if (!redes.length) { aviso('Marque pelo menos uma rede.', true); return; }
  const per = $('#rIntelPeriodo').value;
  const nomePer = { '90': 'últimos 90 dias', '180': 'últimos 6 meses', '365': 'último ano', '0': 'todas as publicações lidas' }[per];
  try {
    const caminho = await trabalhar(pdf ? 'Montando o PDF da Inteligência…' : 'Montando o relatório da Inteligência…', async () => {
      const r0 = $('#iRede').value, p0 = $('#iPeriodo').value;
      const partes = [];
      try {
        for (const rede of redes) {
          $('#iRede').value = rede; $('#iPeriodo').value = per;
          desenharInteligencia();
          const vazio = !$('#iVazio').hidden;
          partes.push({ rede, html: vazio ? `<p class="cinza">${esc($('#iVazio').textContent.trim())}</p>` : $('#iSugestoes').innerHTML + $('#iTipos').innerHTML + (rede !== 'facebook' ? $('#iPublico').innerHTML : '') });
        }
      } finally {
        $('#iRede').value = r0; $('#iPeriodo').value = p0;
        if (!$('section[data-aba="inteligencia"]').hidden) desenharInteligencia();
      }
      const icone = await dataUrlDe('icone.png'), agora = new Date();
      const html = `<!DOCTYPE html>
<html lang="pt-BR"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Inteligência das redes sociais — ${nomePer}</title>
<style>${CSS_RELATORIO}${CSS_INTEL}</style></head><body>
<header class="capa">
  ${icone ? `<img class="logo" src="${icone}" alt="">` : ''}
  <div><div class="marca">Clara Mídias</div><h1>Inteligência das redes sociais</h1>
  <div class="periodo">O que tem funcionado · ${nomePer}</div>
  <div class="cinza">Paróquia São José Operário · PASCOM · gerado em ${agora.toLocaleDateString('pt-BR')} às ${agora.toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })}</div></div>
</header>
<p class="nota">Como ler: cada gráfico compara a <b>mediana</b> (o valor do meio) das publicações de cada grupo — dia da semana, horário, tamanho do texto etc. Entre parênteses, quantas publicações há no grupo; a barra colorida é a melhor. Grupos com poucas publicações aparecem com "—". São cálculos do Clara Mídias a partir dos números das próprias redes.</p>
${partes.map((p, i) => `<section class="rede ${p.rede} intel${i === 0 ? ' primeira' : ''}"><div class="rede-topo"><div><div class="selo-rede">Inteligência</div><h2><span class="bola ${p.rede}"></span>${R_REDES[p.rede]}</h2></div></div>${p.html}</section>`).join('')}
<footer>Gerado pelo Clara Mídias ${esc(EST?.versao || '')}. As sugestões mostram o que aconteceu com as publicações da paróquia; não são garantia de resultado.</footer>
</body></html>`;
      return pedir('relatorioSalvar', { html, pdf, nome: `Inteligencia Clara Midias ${iso(new Date())}` });
    });
    if (caminho) { $('#relatorio').hidden = true; aviso('Relatório salvo: ' + caminho); }
  } catch (e) { aviso(e.message, true); }
}

const CSS_INTEL = `
section.intel.primeira{break-before:auto;page-break-before:auto}
.intel h2{font-size:17px;margin:4px 0} .intel .bloco{border:1px solid #dfe6f0;border-radius:12px;padding:12px 16px;margin:14px 0;background:#fff}
.intel .bloco.destaque{background:#f2f8ff;border-color:#cfe2f6;break-inside:avoid}
.intel .tipo-intel{break-inside:avoid} .intel .tipo-intel h2{font-size:15px;color:#22466e}
.intel .dica{color:#6b7385;font-size:11.5px;margin:4px 0}
.sugestoes{margin:6px 0;padding-left:20px} .sugestoes li{margin:5px 0}
.selo{display:inline-block;font-size:11px;border-radius:10px;padding:1px 8px;white-space:nowrap;background:#e6eef8;color:#22466e;margin-right:4px}
.selo.live,.selo.m-live,.selo.m-video{background:#fde4e4;color:#8a2323} .selo.video{background:#e1ebfb;color:#22466e} .selo.short,.selo.m-reel{background:#f6e2f8;color:#7a2a80}
.selo.m-foto{background:#e0f1f8;color:#1f5a70} .selo.m-carrossel{background:#e7f5dc;color:#3b6a1f}
.grade3{display:grid;grid-template-columns:repeat(2,1fr);gap:10px;margin-top:8px}
.mini{border:1px solid #e3e9f2;border-radius:10px;padding:8px 10px;background:#fbfdff;break-inside:avoid}
.mini.largo{grid-column:1/-1} .mini h3{font-size:12.5px;color:#a8650c;margin:0 0 6px}
.mini .lin{display:grid;grid-template-columns:118px 1fr 70px;gap:6px;align-items:center;font-size:12px;margin:3px 0}
.mini .tr{height:9px;border-radius:5px;background:#c3d4ea} .mini .tr.melhor{background:linear-gradient(90deg,#6fb4ee,#3d86d0)}
.mini .n{text-align:right;color:#4b5468} .mini small{color:#8a93a5}
@media (max-width:700px){.grade3{grid-template-columns:1fr}}
`;
