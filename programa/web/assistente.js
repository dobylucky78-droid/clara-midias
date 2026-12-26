// Clara Mídias — ✍ Assistente de post (0.1.7; capa e lote na 0.1.8; lotes salvos e hashtag da paróquia na 0.1.9).
// Lê a transcrição dos cortes do Cast e sugere título, texto, hashtags, tags e horário. Tudo por regras e pelos
// números das redes da paróquia (cálculos do Clara Mídias) — sem inteligência artificial de fora, nada sai do computador.
'use strict';
let AS = [];   // cortes abertos: {arquivo, nome, origem, ini, fim, transcricao, falas, celebracao, texto}

const semAc = s => String(s || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();

// ------------------------------------------------------------ temas (palavras sem acento)
const TEMAS = [
  { k: 'maria', re: /\b(nossa senhora|maria|mae de deus|virgem|serva do senhor|ave maria)\b/g, nome: 'Nossa Senhora', emoji: '🙏', hash: ['#NossaSenhora', '#Maria'], tags: ['nossa senhora', 'maria', 'mãe de deus'], titulo: 'O que Maria nos ensina hoje' },
  { k: 'natal', re: /\b(natal|menino (deus|jesus)|presepio|encarnacao|se fez carne|nascer|belem)\b/g, nome: 'Natal', emoji: '🌟', hash: ['#Natal', '#MeninoJesus'], tags: ['natal', 'menino jesus', 'encarnação'], titulo: 'Prepare o coração para o Natal' },
  { k: 'chamado', re: /\b(chamado|chama|chamou|vocacao|missao|eis-me|eis me)\b/g, nome: 'Vocação', emoji: '✨', hash: ['#Vocação'], tags: ['vocação', 'chamado de deus', 'missão'], titulo: 'Deus chama você também' },
  { k: 'palavra', re: /\b(palavra de deus|palavra do senhor|escutar|escuta|evangelho)\b/g, nome: 'Palavra de Deus', emoji: '📖', hash: ['#PalavraDeDeus'], tags: ['palavra de deus', 'evangelho'], titulo: 'Deixe a Palavra transformar sua vida' },
  { k: 'luz', re: /\b(luz|trevas|escuridao|iluminar|ilumina)\b/g, nome: 'Luz', emoji: '🕯️', hash: ['#LuzDeCristo'], tags: ['luz de cristo', 'esperança'], titulo: 'Seja luz onde você estiver' },
  { k: 'esperanca', re: /\b(esperanca|alegria|confianca|consolo)\b/g, nome: 'Esperança', emoji: '💛', hash: ['#Esperança'], tags: ['esperança', 'alegria'], titulo: 'Uma palavra de esperança para hoje' },
  { k: 'eucaristia', re: /\b(eucaristia|comunhao|corpo de cristo|altar)\b/g, nome: 'Eucaristia', emoji: '🍞', hash: ['#Eucaristia'], tags: ['eucaristia', 'comunhão'], titulo: 'O tesouro da Eucaristia' },
  { k: 'perdao', re: /\b(perdao|perdoar|misericordia|confissao|reconciliacao)\b/g, nome: 'Misericórdia', emoji: '🤍', hash: ['#Misericórdia', '#Perdão'], tags: ['perdão', 'misericórdia'], titulo: 'O perdão que liberta' },
  { k: 'familia', re: /\b(familia|familias|filhos|casamento|esposos)\b/g, nome: 'Família', emoji: '🏡', hash: ['#Família'], tags: ['família', 'família cristã'], titulo: 'Uma palavra para a sua família' },
  { k: 'oracao', re: /\b(oracao|rezar|reza|orar|rezemos)\b/g, nome: 'Oração', emoji: '🙌', hash: ['#Oração'], tags: ['oração', 'rezar'], titulo: 'Não deixe de rezar' },
  { k: 'cruz', re: /\b(cruz|sofrimento|dor|ressurreicao|ressuscitou)\b/g, nome: 'Cruz', emoji: '✝️', hash: ['#Cruz'], tags: ['cruz', 'sofrimento', 'ressurreição'], titulo: 'A cruz não é o fim' },
  { k: 'espirito', re: /\b(espirito santo)\b/g, nome: 'Espírito Santo', emoji: '🕊️', hash: ['#EspíritoSanto'], tags: ['espírito santo'], titulo: 'Deixe o Espírito Santo agir' },
  { k: 'amor', re: /\b(amor|amar|caridade|proximo)\b/g, nome: 'Amor', emoji: '❤️', hash: ['#AmorDeDeus'], tags: ['amor de deus', 'caridade'], titulo: 'O amor que Deus tem por você' },
  { k: 'fe', re: /\b(fe|crer|acreditar|confiar)\b/g, nome: 'Fé', emoji: '🙏', hash: ['#Fé'], tags: ['fé', 'confiar em deus'], titulo: 'Uma palavra para fortalecer a fé' },
  { k: 'jose', re: /\b(sao jose)\b/g, nome: 'São José', emoji: '🛠️', hash: ['#SãoJosé'], tags: ['são josé'], titulo: 'O exemplo de São José' },
];
const HASH_TEMPO = { 'Advento': '#Advento', 'Natal': '#Natal', 'Quaresma': '#Quaresma', 'Semana Santa': '#SemanaSanta', 'Páscoa': '#Páscoa' };

function temasDe(texto) {
  const n = semAc(texto);
  return TEMAS.map(t => ({ t, c: (n.match(t.re) || []).length })).filter(x => x.c > 0).sort((a, b) => b.c - a.c).slice(0, 3).map(x => x.t);
}

// ------------------------------------------------------------ frases
const SAUDACAO = /^(louvado seja|para sempre seja louvado|bom dia|boa noite|boa tarde|queridos irmaos|amados irmaos|meus irmaos|irmaos e irmas)/;
const MOLE = /^(e |que ele|que ela|porque|entao|mas |falar |assim |ou seja|quer dizer|nesse sentido|por isso|a partir|como |isso |aqui |la |o proprio|melhor dizendo|naturalmente)/;
const FORTE = /\b(deus|senhor|jesus|cristo|maria|nossa senhora|espirito|amor|luz|fe|esperanca|vida|coracao|morada|graca|salvacao|palavra)\b/g;
const PONTA = /\b(de|da|do|das|dos|que|e|a|o|as|os|para|com|em|ou|no|na|um|uma|seu|sua|nos)$/;

function frases(texto) {
  return String(texto || '').replace(/\s+/g, ' ').split(/(?<=[.!?])\s+/).map(s => s.trim()).filter(s => s.length >= 15);
}
function pontuarFrase(s) {
  const n = semAc(s); let p = Math.min(4, (n.match(FORTE) || []).length);
  if (/\b(nos|voce|cada um de nos|somos|sejamos|deixar|deixe)\b/.test(n)) p += 2;
  if (/["“”]/.test(s)) p += 3;
  if (SAUDACAO.test(n)) p -= 6;
  if (MOLE.test(n)) p -= 2;
  if (s.length < 40) p -= 1; else if (s.length <= 160) p += 1;
  if (s.length > 180) p -= 2;
  if (s.length > 240) p -= 2;
  if (/\b(melhor dizendo|ou seja|quer dizer|ne)\b/.test(n)) p -= 2;   // autocorreção falada
  if (/^[a-zà-ú]/.test(s)) p -= 1;   // começa no meio de uma frase
  return p;
}
function cortarEm(s, max) {
  if (s.length <= max) return s;
  const c = s.slice(0, max); const i = Math.max(c.lastIndexOf(', '), c.lastIndexOf('; '));
  return (i > max * 0.5 ? c.slice(0, i) : c.slice(0, c.lastIndexOf(' '))).replace(/[,;:\s]+$/, '') + '…';
}
const maiuscula = s => s ? s[0].toUpperCase() + s.slice(1) : s;

// pedaços curtos (para o título): o que está entre aspas vale mais
function clausulas(texto) {
  const r = [];
  for (const m of String(texto || '').matchAll(/["“]([^"”]{8,70})["”]/g)) r.push({ c: m[1].trim(), p: 9, aspas: true });
  for (const s of frases(texto)) for (let c of s.split(/[,;:]\s+|\s+—\s+/)) {
    c = c.replace(/^["“”'\s]+|["“”'.!?\s]+$/g, '').trim();
    if (c.length < 15) continue;
    const n = semAc(c); let p = 0;
    if (c.length >= 18 && c.length <= 60) p += 3; else if (c.length <= 80) p += 1; else p -= 5;
    if (/^(deus|o senhor|maria|nossa senhora|jesus|que o senhor|que a luz|somos|nos somos|nos tambem|a luz|eis|seja|sejamos)\b/.test(n)) p += 3;
    p += Math.min(3, (n.match(FORTE) || []).length);
    if (MOLE.test(n)) p -= 4;
    if (SAUDACAO.test(n)) p -= 8;
    if (PONTA.test(n)) p -= 4;
    r.push({ c, p });
  }
  return r.sort((a, b) => b.p - a.p);
}

// ------------------------------------------------------------ liturgia
const DIA_MS = 864e5;
const soData = d => new Date(d.getFullYear(), d.getMonth(), d.getDate());
const maisDias = (d, n) => new Date(d.getFullYear(), d.getMonth(), d.getDate() + n);
function nomeCelebracao(q) {
  const d = soData(new Date(q)), L = anoLit(d.getFullYear()), t = tempoLit(d);
  if (d.getDay() === 0) {
    if (t === 'Advento') return `${Math.floor((d - L.advento) / (7 * DIA_MS)) + 1}º Domingo do Advento`;
    if (t === 'Quaresma') return `${Math.floor((d - maisDias(L.cinzas, 4)) / (7 * DIA_MS)) + 1}º Domingo da Quaresma`;
    if (t === 'Semana Santa') return 'Domingo de Ramos';
    if (t === 'Páscoa') { const n = Math.floor((d - L.P) / (7 * DIA_MS)) + 1; return n === 1 ? 'Domingo de Páscoa' : n === 8 ? 'Pentecostes' : `${n}º Domingo da Páscoa`; }
  }
  return 'Santa Missa de ' + d.toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit' });
}
// até quando a homilia "vale": o sábado antes do próximo domingo, ou antes de uma solenidade no meio do caminho
// (Natal e Páscoa: 3 dias antes, porque a paróquia já entra no clima da festa)
function limiteLiturgia(q) {
  const c = soData(new Date(q));
  let lim = maisDias(c, 7 - c.getDay() - 1); if (lim <= c) lim = maisDias(lim, 7);
  for (let d = maisDias(c, 1); d <= lim; d = maisDias(d, 1)) {
    const L = anoLit(d.getFullYear());
    if (+d === +L.natal || +d === +L.P) return maisDias(d, -3);
    if (L.festas.has(d.toDateString())) return maisDias(d, -1);
  }
  return lim;
}
function diasParaNatal(d) { const x = soData(d), n = new Date(x.getFullYear(), 11, 25); return Math.round((n - x) / DIA_MS); }

// ------------------------------------------------------------ horários (números da paróquia)
const JANELAS = [[6, 9], [9, 12], [12, 15], [15, 18], [18, 21], [21, 24]];
function horarios() {
  const reels = (META?.ig?.posts || []).filter(p => p.tipo === 'reel' && alcanceDe(p) != null);
  const online = META?.ig?.publico?.onlinePorHora?.length === 24 ? META.ig.publico.onlinePorHora : null;
  const jan = JANELAS.map(([a, b]) => {
    const l = reels.filter(p => { const h = new Date(p.publicado).getHours(); return h >= a && h < b; }).map(alcanceDe);
    let hora = a + 1;
    if (online) { let best = -1; for (let h = a; h < b; h++) { const v = online[(h + 1) % 24]; if (v > best) { best = v; hora = h; } } }
    return { a, b, n: l.length, med: mediana(l), hora };
  }).filter(j => j.n >= 3);
  const ehHom = p => /homil|padre|\bpe\.|frei|evangelho/i.test(p.texto || '');
  const hom = reels.filter(ehHom).map(alcanceDe), out = reels.filter(p => !ehHom(p)).map(alcanceDe);
  const shorts = (YT?.videos || []).filter(v => v.tipo === 'short' && v.privacidade === 'public');
  return { jan, online, reels: reels.length, hom: { n: hom.length, med: mediana(hom) }, out: { n: out.length, med: mediana(out) }, shorts: shorts.length };
}

// distribui os cortes do início até o limite: 1 por dia se couber; senão 2 ou 3 nos melhores horários
function agendar(n, ini, fim, H) {
  const dias = []; for (let d = soData(ini); d <= fim; d = maisDias(d, 1)) dias.push(d);
  if (!dias.length) dias.push(soData(ini));
  const ord = [...H.jan].sort((x, y) => y.med - x.med);
  const padrao = ord.length ? ord : [{ hora: 19, med: 0 }, { hora: 12, med: 0 }, { hora: 9, med: 0 }];
  const porDia = Math.min(3, Math.ceil(n / dias.length));
  const horas = padrao.slice(0, porDia).map(j => j.hora).sort((a, b) => a - b);
  while (horas.length < porDia) horas.push(Math.min(22, (horas[horas.length - 1] || 9) + 3));
  const r = [], agora = Date.now() + 30 * 60e3;
  // (1.0.6) pedido de 26/12/2026: dois lotes (a Missa de 24/12 e a Homilia de 25/12) caíram nos mesmos horários.
  // Os horários já ocupados na fila (por outros vídeos) ficam de fora: nada a menos de 2 h de um post que ainda vai sair.
  const meus = new Set((typeof AS !== 'undefined' ? AS : []).map(c => c.arquivo));
  const ocupados = (typeof FILA !== 'undefined' ? FILA : [])
    .filter(p => !meus.has(p.corte) && Object.values(p.redes || {}).some(x => ['na fila', 'enviando', 'agendado', 'aguardando', 'publicando'].includes(x.estado)))
    .map(p => +new Date(p.quando));
  const livre = t => !ocupados.some(o => Math.abs(o - t) < 2 * 3600e3);
  for (const d of dias) for (const h of horas) { const t = new Date(d.getFullYear(), d.getMonth(), d.getDate(), h, 0); if (+t > agora && livre(+t)) r.push(t); }
  return { quando: r.slice(0, n), porDia, cabe: r.length >= n, horas };
}

// ------------------------------------------------------------ textos
function hashParoquia(p) { return '#' + String(p || '').replace(/^par[óo]quia\s+/i, '').replace(/[^\p{L}\p{N}]/gu, ''); }
// (0.1.9) hashtag própria da paróquia (campo "Hashtag da paróquia"); na SJO, #SaoJoseOperarioIlha
const PAROQUIA_PADRAO = 'Paróquia São José Operário';
function hashDaParoquia(cfg) {
  const h = String(cfg.hash ?? '').replace(/[^\p{L}\p{N}_]/gu, '');
  if (h) return '#' + h;
  const p = (cfg.paroquia || PAROQUIA_PADRAO).trim();
  return p === PAROQUIA_PADRAO ? '#SaoJoseOperarioIlha' : hashParoquia(p);
}
function sugerir(c, quando) {
  const cfg = PREFS.assistente || {};
  const pregador = (cfg.pregador || '').trim(), paroquia = (cfg.paroquia || 'Paróquia São José Operário').trim(), hp = hashDaParoquia(cfg);
  const texto = c.texto, temas = temasDe(texto), t0 = temas[0];
  const tempo = tempoLit(c.celebracao), celebracao = nomeCelebracao(c.celebracao);
  const dataCel = new Date(c.celebracao).toLocaleDateString('pt-BR');
  const fs = frases(texto).map(s => ({ s, p: pontuarFrase(s) })).sort((a, b) => b.p - a.p);
  const f1 = fs[0]?.s || '', f2 = fs.find(x => x.s !== f1 && x.p > 0)?.s || '';
  const cls = clausulas(texto); const cl = cls[0]?.c || '';
  const emoji = t0?.emoji || '🙏';
  const titulos = [];
  if (cl) titulos.push(`${cls[0].aspas ? '"' + cl + '"' : maiuscula(cl)} ${emoji} | Homilia`);
  if (t0) titulos.push(`${t0.titulo} ${emoji} | Homilia`);
  if (quando && tempo === 'Advento') {
    const n = diasParaNatal(quando);
    if (n > 0 && n <= 10 && cl) titulos.push(`${n === 1 ? 'Amanhã é Natal' : `Faltam ${n} dias para o Natal`}: ${cls[0].aspas ? '"' + cl + '"' : cl.charAt(0).toLowerCase() + cl.slice(1)}`);
  } else if (HASH_TEMPO[tempo] && t0) titulos.push(`${NO_TEMPO[tempo]}: ${t0.titulo.charAt(0).toLowerCase() + t0.titulo.slice(1)} ${emoji}`);
  const tit = [...new Set(titulos)].map(x => x.length > 100 ? cortarEm(x, 98) : x);

  const hashs = [...new Set(['#Homilia', HASH_TEMPO[tempo], ...temas.flatMap(t => t.hash), '#FéCatólica'].filter(Boolean))];
  const assin = `Trecho da homilia${pregador ? ' de ' + pregador : ''} · ${celebracao} (${dataCel}) · ${paroquia}.`;
  const aspas = t => /["“”]/.test(t) ? t : '“' + t + '”';
  const descYt = [f1 ? aspas(cortarEm(f1, 220)) : '', f2 ? cortarEm(f2, 200) : '', '', assin,
    '👉 Inscreva-se no canal e compartilhe com quem precisa ouvir esta palavra.', '', ['#Shorts', ...hashs.slice(0, 4), hp].join(' ')].join('\n').replace(/\n{3,}/g, '\n\n').trim();
  const legenda = [`${emoji} ${f1 ? cortarEm(f1, 220) : ''}`.trim(), f2 ? cortarEm(f2, 200) : '', '', '✨ ' + assin,
    '💬 Comente "Amém" se esta palavra tocou você e compartilhe com quem precisa ouvir.', '', [...hashs.slice(0, 7), hp].join(' ')].join('\n').replace(/\n{3,}/g, '\n\n').trim();
  const tagsL = ['homilia', 'homilia de hoje', hp.slice(1).toLowerCase(), ...temas.flatMap(t => t.tags), tempo !== 'Tempo Comum' ? tempo.toLowerCase() : null,
    celebracao.toLowerCase(), 'palavra de deus', 'reflexão católica', 'igreja católica', 'fé católica', paroquia.toLowerCase(), pregador ? pregador.toLowerCase() : null, 'padre'];
  const tags = []; let tam = 0;
  for (const x of [...new Set(tagsL.filter(Boolean))]) { if (tam + x.length + 2 > 480) break; tags.push(x); tam += x.length + 2; }

  // dicas sobre o próprio corte
  const dicas = [];
  const dura = c.ini != null ? c.fim - c.ini : null;
  if (c.falas?.length) {
    const p0 = c.falas[0];
    if (/^(louvado seja|para sempre seja louvado|bom dia|boa tarde|boa noite|a paz do senhor)/.test(semAc(p0.t)) && c.falas[1]) dicas.push(`Começa com a saudação ("${esc(cortarEm(p0.t, 40))}"). Se der, comece o corte em <b>${dur(c.falas[1].i)}</b> da homilia — os 2 primeiros segundos decidem se a pessoa fica.`);
    else if (/^[a-zà-ú]/.test(p0.t.trim())) dicas.push(`Começa no meio de uma frase ("${esc(cortarEm(p0.t, 40))}"): veja se dá para começar um pouco antes ou numa frase inteira.`);
  }
  if (dura != null && dura > 180) dicas.push('Passa de 3 minutos: o YouTube não aceita como Short (vai como vídeo comum).');
  else if (dura != null && dura > 90) dicas.push(`Tem ${dur(dura)}: mais longo que a maioria dos reels. Se der, comece mais perto da frase forte.`);
  dicas.push('Legenda grande na tela: boa parte do público é mais velha e muita gente assiste sem som.');
  if (!c.falas?.length) dicas.unshift('Não achei a transcrição deste corte: escreva (ou cole) o texto falado logo abaixo, em "Texto do corte".');
  // capa (0.1.8): título curto (a frase forte, se for curta; senão o do tema), frase de apoio e rodapé
  const tCapa = cl && cl.length <= 34 ? maiuscula(cl) : (t0?.titulo || maiuscula(cortarEm(cl, 34).replace(/…$/, '')));
  const subCapa = t0 && t0.titulo !== tCapa ? t0.titulo : (tempo === 'Advento' ? 'Preparemos o Natal' : '');
  const capa = { topo: celebracao.toUpperCase(), titulo: tCapa, sub: subCapa, rodape: 'Homilia' + (pregador ? ' · ' + pregador : '') };
  return { titulos: tit, descYt, legenda, tags: tags.join(', '), hashs: hashs.join(' '), temas: temas.map(t => t.nome), celebracao, dicas, capa };
}

// ------------------------------------------------------------ tela
function cfgAs() { return PREFS.assistente || (PREFS.assistente = { paroquia: 'Paróquia São José Operário', yt: true, ig: true }); }
function isoData(d) { return isoDia(d); }
function lerData(id) { const v = $(id).value; return v ? new Date(v + 'T00:00') : null; }
const fmtQuando = d => `${DIAS3[d.getDay()]} ${d.toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit' })} às ${d.getHours()}h`;

function desenharAssistente() {
  const cfg = cfgAs();
  if (document.activeElement !== $('#asPregador')) $('#asPregador').value = cfg.pregador || '';
  if (document.activeElement !== $('#asParoquia')) $('#asParoquia').value = cfg.paroquia || 'Paróquia São José Operário';
  if (document.activeElement !== $('#asHash')) $('#asHash').value = hashDaParoquia(cfg);
  desenharLotes();
  $('#asYt').checked = cfg.yt !== false; $('#asIg').checked = cfg.ig !== false;
  $('#asVazio').hidden = AS.length > 0; $('#asPlano').hidden = !AS.length;
  if (!AS.length) { $('#asCortes').innerHTML = ''; return; }
  const H = horarios();
  const ini = lerData('#asInicio'), fim = lerData('#asFim');
  const ag = agendar(AS.length, ini, fim, H);
  // horários de um lote salvo valem até alguém mudar as datas (0.1.9)
  AS.forEach((c, i) => { if (c.qSalvo) ag.quando[i] = c.qSalvo; }); if (AS.every(c => c.qSalvo)) ag.cabe = true;
  const redes = [cfg.yt !== false ? 'YouTube Shorts' : null, cfg.ig !== false ? 'Reels' : null].filter(Boolean).join(' + ') || '—';
  const expl = [];
  if (H.jan.length) {
    const ord = [...H.jan].sort((x, y) => y.med - x.med).slice(0, 3);
    expl.push(`Nos ${H.reels} reels do Instagram, as melhores faixas para publicar foram ${ord.map(j => `<b>${j.a}h–${j.b}h</b> (mediana de ${curto(j.med)} de alcance)`).join(', ')}.`);
  }
  if (H.online) { const i = melhorJanela(H.online); expl.push(`Os seguidores estão mais online entre <b>${i}h e ${(i + 3) % 24}h</b>: o horário sugerido é pouco antes do pico.`); }
  if (H.hom.n >= 3 && H.out.n >= 3) expl.push(`Reels de homilia: mediana de <b>${curto(H.hom.med)}</b> de alcance, contra ${curto(H.out.med)} dos outros reels${H.hom.med > H.out.med ? ` (${Math.round((H.hom.med / H.out.med - 1) * 100)}% a mais)` : ''}.`);
  if (cfg.yt !== false) expl.push(H.shorts >= 8 ? `No YouTube, o canal tem ${H.shorts} Shorts para comparar.` : `No YouTube o canal tem só ${H.shorts} Short${H.shorts === 1 ? '' : 's'} — poucos para concluir; os horários seguem o Instagram (o público é praticamente o mesmo).`);
  if (fim) expl.push(`A homilia vale até <b>${fim.toLocaleDateString('pt-BR', { weekday: 'long', day: '2-digit', month: '2-digit' })}</b> (depois a liturgia muda)${ag.porDia > 1 ? `: por isso ficam <b>${ag.porDia} por dia</b>` : ''}.`);
  if (!ag.cabe) expl.push(`<span class="as-ruim">⚠ Não cabem todos os cortes até essa data, nem com 3 por dia. Escolha menos cortes ou estenda a data.</span>`);
  $('#asPlano').innerHTML = `<h2>📅 Quando publicar (${redes})</h2>
    <table class="tabela as-plano"><thead><tr><th>#</th><th>Quando</th><th>Corte</th><th>Duração</th></tr></thead><tbody>
    ${AS.map((c, i) => `<tr><td>${i + 1}</td><td>${ag.quando[i] ? fmtQuando(ag.quando[i]) : '<span class="as-ruim">não cabe</span>'}</td><td>${esc(c.titCurto || c.nome)}</td><td>${c.ini != null ? dur(c.fim - c.ini) : '—'}</td></tr>`).join('')}
    </tbody></table>
    <ul class="sugestoes">${expl.map(e => `<li>${e}</li>`).join('')}</ul>
    <p class="dica">Cálculos do Clara Mídias com os números das redes da paróquia. Publique o mesmo corte como Short e como Reel no mesmo horário; nas primeiras horas, responda aos comentários.</p>
    <p><button type="button" id="asSalvarLote" class="pri">💾 Salvar sugestões deste lote</button>
      <button type="button" id="asAgendarTodos" class="pri">📤 Agendar todos</button>
      <span class="cinza">Grava, na pasta dos cortes, um texto com tudo organizado por dia de publicação (e guarda o que você editou: ao abrir estes cortes de novo, volta como estava).</span></p>`;

  $('#asCortes').innerHTML = AS.map((c, i) => {
    const s = sugerir(c, ag.quando[i]); const ed = c.ed || (c.ed = {});
    c._s = s; c._q = ag.quando[i]; c.titCurto = ed.tit || s.titulos[0] || c.nome;
    // (0.1.8) o que a pessoa editar fica guardado no corte (e vai junto em "Salvar sugestões")
    const caixa = (rot, txt, linhas, id, k) => `<div class="as-campo"><div class="as-rot">${rot} <button type="button" class="as-copiar" data-copiar="${id}">📋 Copiar</button>${ed[k] != null ? ` <button type="button" class="as-copiar" data-voltar="${k}" data-i="${i}" title="Voltar ao texto sugerido">↺ sugerido</button>` : ''}</div>
      <textarea id="${id}" rows="${linhas}" spellcheck="false" data-ed="${k}" data-i="${i}">${esc(ed[k] ?? txt)}</textarea></div>`;
    return `<div class="bloco as-corte">
      <div class="bloco-topo"><h2>#${i + 1} · ${ag.quando[i] ? fmtQuando(ag.quando[i]) : 'sem horário'}
          ${c.url ? `<button type="button" class="pri as-agendar" data-agendar="${i}">📤 Agendar</button>` : ''} <span data-na-fila="${i}"></span></h2>
        <span class="cinza">${c.ausente ? '<span class="as-ruim">⚠ vídeo não está mais na pasta (só os textos)</span> · ' : ''}${esc(c.nome)}${c.ini != null ? ' · ' + dur(c.fim - c.ini) : ''} · ${esc(s.celebracao)}${s.temas.length ? ' · temas: ' + esc(s.temas.join(', ')) : ''}</span></div>
      <div class="as-rot">Títulos sugeridos (clique em ✔ para usar)</div>
      ${s.titulos.map((t, k) => `<div class="as-titulo"><button type="button" class="as-copiar" data-usar="${esc(t)}" data-i="${i}" title="Usar este título">✔</button> <span>${esc(t)}</span> <small class="cinza">${t.length}</small> <button type="button" class="as-copiar" data-texto="${esc(t)}">📋</button></div>`).join('') || '<p class="cinza">Sem texto para sugerir título.</p>'}
      <div class="as-campo"><div class="as-rot">Título que vai usar <button type="button" class="as-copiar" data-copiar="asTi${i}">📋 Copiar</button></div>
        <input type="text" id="asTi${i}" class="as-tit-usar" data-ed="tit" data-i="${i}" value="${esc(c.titCurto)}"></div>
      <div class="as-duas">
        ${cfgAs().yt !== false ? caixa('Descrição do YouTube', s.descYt, 9, 'asDy' + i, 'dy') : ''}
        ${cfgAs().ig !== false ? caixa('Legenda do Reels (Instagram/Facebook)', s.legenda, 9, 'asLg' + i, 'lg') : ''}
      </div>
      ${cfgAs().yt !== false ? caixa('Tags do YouTube (campo "Tags", separadas por vírgula)', s.tags, 3, 'asTg' + i, 'tg') : ''}
      <ul class="sugestoes">${s.dicas.map(d => `<li>${d}</li>`).join('')}</ul>
      ${c.url ? htmlCapa(c, i, s) : ''}
      <details class="as-texto"><summary>Texto do corte ${c.transcricao ? '(transcrição do Cast — corrija se algo saiu errado; as sugestões se refazem)' : '(sem transcrição — escreva aqui)'}</summary>
        <textarea data-texto-corte="${i}" rows="6">${esc(c.texto)}</textarea></details>
    </div>`;
  }).join('');
  $$('#asCortes [data-copiar]').forEach(b => b.onclick = () => copiar($('#' + b.dataset.copiar).value));
  $$('#asCortes .as-copiar[data-texto]').forEach(b => b.onclick = () => copiar(b.dataset.texto));
  $$('#asCortes [data-texto-corte]').forEach(t => t.onchange = () => { AS[+t.dataset.textoCorte].texto = t.value; desenharAssistente(); });
  $('#asPlano').querySelectorAll('td:nth-child(3)').forEach((td, i) => td.textContent = AS[i].titCurto || AS[i].nome);
  $$('#asCortes [data-ed]').forEach(t => t.oninput = () => { const c = AS[+t.dataset.i]; c.ed[t.dataset.ed] = t.value; if (t.dataset.ed === 'tit') c.titCurto = t.value; });
  $$('#asCortes [data-voltar]').forEach(b => b.onclick = () => { delete AS[+b.dataset.i].ed[b.dataset.voltar]; desenharAssistente(); });
  $$('#asCortes [data-usar]').forEach(b => b.onclick = () => { const c = AS[+b.dataset.i]; c.ed.tit = b.dataset.usar; desenharAssistente(); });
  $('#asSalvarLote').onclick = salvarLote;
  // (0.1.9) agendar nas redes (publicar.js)
  $('#asAgendarTodos').onclick = () => abrirAgendar(AS.map((c, i) => i).filter(i => AS[i].url));
  $$('#asCortes [data-agendar]').forEach(b => b.onclick = () => abrirAgendar([+b.dataset.agendar]));
  if (typeof marcarNaFila === 'function') marcarNaFila();
  ligarCapas();
}

// ------------------------------------------------------------ capa (0.1.8)
// Um quadro do próprio corte (1080×1920), escurecido embaixo (tapa a legenda gravada no vídeo), com a faixa do dia
// litúrgico, o título, a frase de apoio e o rodapé. Grava em JPG ao lado do corte: "<corte> - capa.jpg".
const CAPA = { w: 1080, h: 1920, fundo: '18,10,32', roxo: '#5c2d91', ouro: '#ecc45c' };
const fonteCapa = (peso, px) => `${peso} ${px}px "Segoe UI Black", "Segoe UI", sans-serif`;

function htmlCapa(c, i, s) {
  const cp = c.cp || (c.cp = { aberta: false, t: null, ...s.capa });
  const d = c.ini != null ? c.fim - c.ini : 60;
  const campo = (rot, k) => `<label>${rot}<input type="text" data-capa-campo="${k}" data-i="${i}" value="${esc(cp[k] || '')}"></label>`;
  return `<div class="as-capa">
    <button type="button" data-capa-abrir="${i}">🖼 ${cp.aberta ? 'Fechar capa' : 'Gerar capa'}</button>
    ${c.capa ? `<span class="cinza">capa gravada: ${esc(c.capa)}</span> <button type="button" class="as-copiar" data-capa-mostrar="${i}">📂 Mostrar na pasta</button>` : ''}
    <div class="as-capa-corpo" ${cp.aberta ? '' : 'hidden'}>
      <canvas width="${CAPA.w}" height="${CAPA.h}" data-capa-tela="${i}"></canvas>
      <div class="as-capa-campos">
        <div class="as-rot">Imagem do vídeo</div>
        <div class="as-capa-quadro"><button type="button" class="as-copiar" data-capa-passo="-2" data-i="${i}">◀ 2s</button>
          <input type="range" min="0" max="${Math.max(1, d - 0.5).toFixed(1)}" step="0.5" value="${cp.t ?? Math.min(6, d / 3)}" data-capa-t="${i}">
          <button type="button" class="as-copiar" data-capa-passo="2" data-i="${i}">2s ▶</button> <span class="cinza" data-capa-tempo="${i}"></span></div>
        ${campo('Faixa de cima', 'topo')}${campo('Título', 'titulo')}${campo('Frase de apoio (dourada)', 'sub')}${campo('Rodapé', 'rodape')}
        <p class="dica">Escolha um quadro com o rosto bem visível e o olhar para a frente. O título quebra a linha sozinho.</p>
        <button type="button" class="pri" data-capa-salvar="${i}">💾 Salvar capa na pasta do corte</button>
      </div>
    </div></div>`;
}

function videoCapa(c) {
  if (c._v) return c._v;
  const v = document.createElement('video');
  v.crossOrigin = 'anonymous'; v.muted = true; v.preload = 'auto'; v.src = c.url;
  v.addEventListener('seeked', () => { pintarCapa(c); setTimeout(() => pintarCapa(c), 250); });   // às vezes o quadro novo chega um pouco depois
  v.addEventListener('loadeddata', () => { v.currentTime = c.cp.t ?? Math.min(6, (v.duration || 18) / 3); });
  v.addEventListener('error', () => aviso('Não consegui abrir o vídeo deste corte para montar a capa.', true));
  return (c._v = v);
}

function quebrar(ctx, txt, max, linhasMax) {
  const pal = String(txt || '').trim().split(/\s+/).filter(Boolean); if (!pal.length) return [];
  if (linhasMax === 2 && pal.length > 1) {   // duas linhas equilibradas
    let melhor = null;
    for (let k = 1; k < pal.length; k++) {
      const a = pal.slice(0, k).join(' '), b = pal.slice(k).join(' ');
      const w = Math.max(ctx.measureText(a).width, ctx.measureText(b).width);
      if (!melhor || w < melhor.w) melhor = { w, l: [a, b] };
    }
    if (ctx.measureText(pal.join(' ')).width <= max * 0.62) return [pal.join(' ')];
    return melhor.l;
  }
  const l = []; let at = '';
  for (const p of pal) { const t = at ? at + ' ' + p : p; if (ctx.measureText(t).width > max && at) { l.push(at); at = p; } else at = t; }
  if (at) l.push(at); return l;
}

function pintarCapa(c) {
  const tela = document.querySelector(`[data-capa-tela="${AS.indexOf(c)}"]`); if (!tela) return;
  const ctx = tela.getContext('2d'), { w: W, h: H } = CAPA, cp = c.cp, v = c._v;
  ctx.fillStyle = `rgb(${CAPA.fundo})`; ctx.fillRect(0, 0, W, H);
  if (v && v.readyState >= 2 && v.videoWidth) {   // preencher 1080×1920 sem deformar
    const e = Math.max(W / v.videoWidth, H / v.videoHeight), vw = v.videoWidth * e, vh = v.videoHeight * e;
    ctx.drawImage(v, (W - vw) / 2, (H - vh) / 2, vw, vh);
  }
  const g = ctx.createLinearGradient(0, 900, 0, 1230);
  g.addColorStop(0, `rgba(${CAPA.fundo},0)`); g.addColorStop(1, `rgba(${CAPA.fundo},0.98)`);
  ctx.fillStyle = g; ctx.fillRect(0, 900, W, 330);
  ctx.fillStyle = `rgb(${CAPA.fundo})`; ctx.fillRect(0, 1230, W, H - 1230);   // opaco: tapa de vez a legenda gravada no vídeo
  ctx.textAlign = 'center'; ctx.textBaseline = 'alphabetic';
  let y = 1130;
  if (cp.topo) {   // faixa do dia litúrgico
    ctx.font = fonteCapa(700, 44); const tw = Math.min(W - 80, ctx.measureText(cp.topo).width);
    ctx.fillStyle = CAPA.roxo; ctx.beginPath(); ctx.roundRect(W / 2 - tw / 2 - 30, y, tw + 60, 74, 37); ctx.fill();
    ctx.fillStyle = '#fff'; ctx.textBaseline = 'middle'; ctx.fillText(cp.topo, W / 2, y + 39, W - 100); ctx.textBaseline = 'alphabetic';
    y += 110;
  }
  if (cp.titulo) {
    let px = 118, l;
    for (; px >= 60; px -= 4) { ctx.font = fonteCapa(900, px); l = quebrar(ctx, cp.titulo, 960, px > 84 ? 2 : 3); if (l.length <= (px > 84 ? 2 : 3) && l.every(x => ctx.measureText(x).width <= 960)) break; }
    ctx.lineJoin = 'round'; ctx.lineWidth = 8; ctx.strokeStyle = `rgb(${CAPA.fundo})`; ctx.fillStyle = '#fff';
    for (const x of l) { y += px * 1.02; ctx.strokeText(x, W / 2, y); ctx.fillText(x, W / 2, y); }
    y += 24;
  }
  if (cp.sub) {
    let px = 50; ctx.font = fonteCapa(700, px);
    while (ctx.measureText(cp.sub).width > 940 && px > 30) ctx.font = fonteCapa(700, px -= 2);
    ctx.fillStyle = CAPA.ouro; y += px * 1.1; ctx.fillText(cp.sub, W / 2, y);
  }
  if (cp.rodape) { ctx.font = fonteCapa(700, 40); ctx.fillStyle = '#e6e1f0'; ctx.fillText(cp.rodape, W / 2, Math.max(1715, y + 90), W - 100); }
  const tt = document.querySelector(`[data-capa-tempo="${AS.indexOf(c)}"]`);
  if (tt && v) tt.textContent = dur(v.currentTime || 0) + (c.ini != null ? ` (${dur(c.ini + (v.currentTime || 0))} da homilia)` : '');
}

function ligarCapas() {
  const porI = el => AS[+(el.dataset.i ?? el.dataset.capaAbrir ?? el.dataset.capaT ?? el.dataset.capaSalvar ?? el.dataset.capaMostrar)];
  $$('#asCortes [data-capa-abrir]').forEach(b => b.onclick = () => { const c = porI(b); c.cp.aberta = !c.cp.aberta; desenharAssistente(); });
  $$('#asCortes [data-capa-campo]').forEach(inp => inp.oninput = () => { const c = porI(inp); c.cp[inp.dataset.capaCampo] = inp.value; pintarCapa(c); });
  $$('#asCortes [data-capa-t]').forEach(r => r.oninput = () => { const c = porI(r); c.cp.t = +r.value; if (c._v) c._v.currentTime = c.cp.t; });
  $$('#asCortes [data-capa-passo]').forEach(b => b.onclick = () => {
    const c = porI(b), r = document.querySelector(`[data-capa-t="${b.dataset.i}"]`);
    r.value = Math.max(0, Math.min(+r.max, +r.value + +b.dataset.capaPasso)); r.oninput();
  });
  $$('#asCortes [data-capa-mostrar]').forEach(b => b.onclick = () => pedir('assistenteMostrar', { arquivo: porI(b).arquivo }));
  $$('#asCortes [data-capa-salvar]').forEach(b => b.onclick = async () => {
    const c = porI(b), tela = document.querySelector(`[data-capa-tela="${b.dataset.capaSalvar}"]`);
    const r0 = document.querySelector(`[data-capa-t="${b.dataset.capaSalvar}"]`), v = c._v;
    if (v && r0) {   // garante o quadro escolhido (o vídeo às vezes ainda mostra o anterior)
      b.disabled = true;
      v.currentTime = +r0.value;
      await new Promise(ok => { v.addEventListener('seeked', ok, { once: true }); setTimeout(ok, 4000); });
      await new Promise(ok => setTimeout(ok, 350));
      pintarCapa(c); b.disabled = false;
    }
    let jpg; try { jpg = tela.toDataURL('image/jpeg', 0.92); } catch (e) { aviso('Não deu para gravar a capa: ' + e.message, true); return; }
    try {
      const r = await pedir('assistenteSalvarCapa', { arquivo: c.arquivo, jpg });
      c.capa = r.nome; desenharAssistente(); aviso('Capa gravada na pasta do corte: ' + r.nome);
    } catch (e) { aviso(e.message, true); }
  });
  for (const c of AS) if (c.cp?.aberta && c.url) { videoCapa(c); pintarCapa(c); if (c._v.readyState >= 2) c._v.currentTime = c.cp.t ?? c._v.currentTime; }
}
// ------------------------------------------------------------ salvar sugestões do lote (0.1.8)
// Um lote = os cortes abertos juntos (uma homilia). Grava na pasta dos cortes "Sugestões de posts - homilia <data>.txt"
// (para ler/copiar, organizado por dia de publicação) e um .json com o que foi editado (volta ao abrir os cortes de novo).
const nomeLote = () => 'Sugestões de posts - homilia ' + isoDia(new Date(AS[0].celebracao));
const DIA_LONGO = d => d.toLocaleDateString('pt-BR', { weekday: 'long', day: '2-digit', month: '2-digit' });

function textoLote() {
  const cfg = cfgAs(), c0 = AS[0], s0 = c0._s || sugerir(c0);
  const L = [`SUGESTÕES DE POSTS — homilia de ${new Date(c0.celebracao).toLocaleDateString('pt-BR')} (${s0.celebracao})${cfg.pregador ? ' · ' + cfg.pregador : ''}`,
    `${cfg.paroquia || ''} · Clara Mídias, ${new Date().toLocaleString('pt-BR')}`, ''];
  const ord = AS.map((c, i) => ({ c, i })).sort((a, b) => (a.c._q?.getTime() ?? 9e15) - (b.c._q?.getTime() ?? 9e15));
  let dia = null;
  for (const { c, i } of ord) {
    const q = c._q, d = q ? DIA_LONGO(q) : 'Sem horário';
    if (d !== dia) { L.push('', `==================== ${d.toUpperCase()} ====================`); dia = d; }
    const s = c._s || sugerir(c, q), ed = c.ed || {};
    L.push('', `--- ${q ? q.getHours() + 'h' : '—'} · #${i + 1} · ${c.nome}${c.ini != null ? ' (' + dur(c.fim - c.ini) + ')' : ''} ---`,
      `Título: ${ed.tit || s.titulos[0] || ''}`);
    if (c.capa) L.push(`Capa: ${c.capa}`);
    if (cfg.yt !== false) L.push('', '[Descrição do YouTube]', ed.dy ?? s.descYt, '', '[Tags do YouTube]', ed.tg ?? s.tags);
    if (cfg.ig !== false) L.push('', '[Legenda do Reels — Instagram/Facebook]', ed.lg ?? s.legenda);
  }
  return L.join('\r\n') + '\r\n';
}

async function salvarLote() {
  if (!AS.length) return;
  const base = AS.find(c => !c.ausente);
  if (!base) { aviso('Os vídeos deste lote não estão mais na pasta: dá para consultar, mas não para gravar de novo.', true); return; }
  const cfg = cfgAs();
  const dados = {
    versao: 2, salvo: new Date().toISOString(), inicio: $('#asInicio').value, fim: $('#asFim').value,
    celebracao: AS[0].celebracao, celebracaoNome: nomeCelebracao(AS[0].celebracao), pregador: cfg.pregador || '', paroquia: cfg.paroquia || '',
    cortes: AS.map(c => {
      const s = c._s || sugerir(c, c._q), ed = c.ed || {};
      return {
        nome: c.nome, arquivo: c.arquivo, celebracao: c.celebracao, ini: c.ini, fim: c.fim, quando: c._q ? c._q.toISOString() : null,
        ed, texto: c.texto, capaArquivo: c.capa || null,
        final: { tit: ed.tit || s.titulos[0] || '', dy: ed.dy ?? s.descYt, lg: ed.lg ?? s.legenda, tg: ed.tg ?? s.tags },   // como ficou, para consultar depois
        capa: c.cp ? { t: c.cp.t, topo: c.cp.topo, titulo: c.cp.titulo, sub: c.cp.sub, rodape: c.cp.rodape } : null,
      };
    }),
  };
  try {
    const r = await pedir('assistenteSalvarLote', { arquivo: base.arquivo, nome: nomeLote(), texto: textoLote(), json: JSON.stringify(dados, null, 1) });
    aviso('Sugestões gravadas na pasta dos cortes (' + r.nome + ') e guardadas em 📚 Lotes salvos.');
    carregarLotes();
  } catch (e) { aviso(e.message, true); }
}

// aplica o que foi salvo (edições, textos, campos da capa, datas) aos cortes abertos
function aplicarLote(d) {
  for (const s of d.cortes || []) {
    const c = AS.find(x => x.nome === s.nome); if (!c) continue;
    c.ed = Object.assign({}, c.ausente ? s.final : null, s.ed || {});
    if (s.texto) c.texto = s.texto;
    c.qSalvo = s.quando ? new Date(s.quando) : null;
    if (s.capa) c.cp = { aberta: false, ...s.capa };
  }
  if (d.inicio) $('#asInicio').value = d.inicio;
  if (d.fim) $('#asFim').value = d.fim;
}

async function restaurarLote() {
  try {
    const base = AS.find(c => c.arquivo); if (!base) return null;
    const j = await pedir('assistenteLerLote', { arquivo: base.arquivo, nome: nomeLote() }); if (!j) return null;
    const d = JSON.parse(j); aplicarLote(d); carregarLotes(); return d;
  } catch { return null; }
}

// ------------------------------------------------------------ 📚 lotes salvos (0.1.9)
let LOTES = null;
async function carregarLotes() {
  try { LOTES = await pedir('assistenteLotes'); } catch { LOTES = []; }
  desenharLotes();
}
function desenharLotes() {
  if (LOTES === null) { LOTES = []; carregarLotes(); return; }
  const det = $('#asLotesDet'); det.hidden = !LOTES.length;
  if (!LOTES.length) return;
  $('#asLotesN').textContent = `(${LOTES.length})`;
  const ord = [...LOTES].sort((a, b) => String(b.celebracao || '').localeCompare(String(a.celebracao || '')));
  $('#asLotes').innerHTML = `<table class="tabela"><thead><tr><th>Homilia</th><th>Celebração</th><th>Cortes</th><th>Títulos</th><th>Salvo em</th><th></th></tr></thead><tbody>
    ${ord.map(l => `<tr${l.existe ? '' : ' class="cinza"'}>
      <td>${l.celebracao ? new Date(l.celebracao).toLocaleDateString('pt-BR') : '—'}${l.pregador ? '<br><small class="cinza">' + esc(l.pregador) + '</small>' : ''}</td>
      <td>${esc(l.nomeCel || '')}</td><td>${l.cortes || '—'}</td>
      <td><small>${l.titulos?.length ? l.titulos.map(esc).join('<br>') : '<span class="cinza">—</span>'}</small></td>
      <td>${l.salvo ? new Date(l.salvo).toLocaleString('pt-BR', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' }) : '—'}</td>
      <td style="white-space:nowrap">${l.existe
        ? `<button type="button" class="pri" data-lote-abrir="${esc(l.json)}">Abrir</button> <button type="button" class="as-copiar" data-lote-pasta="${esc(l.json)}" title="Mostrar na pasta">📂</button>`
        : '<span class="as-ruim">arquivo movido ou apagado</span>'}
        <button type="button" class="as-copiar" data-lote-esquecer="${esc(l.json)}" title="Tirar da lista (não apaga nada da pasta)">✕</button></td></tr>`).join('')}
    </tbody></table>
    <p class="dica">Cada lote fica gravado na pasta dos cortes; aqui é só a lista para achar depois. Abrir um lote traz de volta os textos como ficaram (mesmo que os vídeos tenham sido apagados).</p>`;
  $$('#asLotes [data-lote-abrir]').forEach(b => b.onclick = () => abrirLote(b.dataset.loteAbrir));
  $$('#asLotes [data-lote-pasta]').forEach(b => b.onclick = () => pedir('assistenteMostrarLote', { json: b.dataset.lotePasta }));
  $$('#asLotes [data-lote-esquecer]').forEach(b => b.onclick = async () => { LOTES = await pedir('assistenteEsquecerLote', { json: b.dataset.loteEsquecer }); desenharLotes(); });
}
async function abrirLote(json) {
  try {
    const r = await pedir('assistenteAbrirLote', { json }); const d = JSON.parse(r.json);
    for (const c of AS) if (c._v) { c._v.removeAttribute('src'); c._v.load(); }
    AS = (d.cortes || []).map((s, i) => r.cortes[i]
      ? Object.assign(r.cortes[i], { texto: (r.cortes[i].falas || []).map(f => f.t).join(' ') })
      : { arquivo: s.arquivo || null, nome: s.nome, origem: s.nome, ini: s.ini ?? null, fim: s.fim ?? null, celebracao: s.celebracao || d.celebracao,
          falas: [], texto: s.texto || '', ausente: true });
    aplicarLote(d); desenharAssistente();
    $('#asLotesDet').open = false;
    const aus = AS.filter(c => c.ausente).length;
    aviso(`Lote aberto: ${AS.length} corte${AS.length > 1 ? 's' : ''}` + (aus ? ` (${aus} sem o vídeo na pasta — só os textos)` : '') + '.', !!aus);
    $('#asPlano').scrollIntoView({ behavior: 'smooth' });
  } catch (e) { aviso(e.message, true); }
}

function copiar(t) { navigator.clipboard.writeText(t).then(() => aviso('Copiado.'), () => aviso('Não deu para copiar — selecione e use Ctrl+C.', true)); }

function datasPadrao() {
  const c = AS[0]?.celebracao; if (!c) return;
  const agora = new Date(), ini = agora.getHours() < 11 ? soData(agora) : maisDias(soData(agora), 1);
  const lim = limiteLiturgia(c);
  $('#asInicio').value = isoData(ini); $('#asFim').value = isoData(lim < ini ? ini : lim);
}

$('#asAbrir').onclick = async () => {
  try {
    const r = await pedir('assistenteAbrir'); if (!r || !r.length) return;
    AS = r.map(c => Object.assign(c, { texto: (c.falas || []).map(f => f.t).join(' ') }))
      .sort((a, b) => a.origem.localeCompare(b.origem) || (a.ini ?? 0) - (b.ini ?? 0));
    datasPadrao();
    const lote = await restaurarLote();
    desenharAssistente();
    if (lote) aviso(`Voltaram as sugestões salvas em ${new Date(lote.salvo).toLocaleString('pt-BR')} (o que você tinha editado).`);
    const sem = AS.filter(c => !c.falas?.length).length;
    if (lote) return;
    aviso(`${AS.length} corte${AS.length > 1 ? 's' : ''} aberto${AS.length > 1 ? 's' : ''}` + (sem ? ` (${sem} sem transcrição)` : '') + '.', !!sem);
  } catch (e) { aviso(e.message, true); }
};
['#asPregador', '#asParoquia', '#asHash'].forEach(id => $(id).onchange = () => { const c = cfgAs(); c.pregador = $('#asPregador').value.trim(); c.paroquia = $('#asParoquia').value.trim() || 'Paróquia São José Operário'; c.hash = $('#asHash').value.trim(); salvarPrefs(); desenharAssistente(); });
['#asYt', '#asIg'].forEach(id => $(id).onchange = () => { const c = cfgAs(); c.yt = $('#asYt').checked; c.ig = $('#asIg').checked; salvarPrefs(); desenharAssistente(); });
['#asInicio', '#asFim'].forEach(id => $(id).onchange = () => { AS.forEach(c => delete c.qSalvo); desenharAssistente(); });
