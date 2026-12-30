'use strict'
// Only draws and edits. What a course is and where the autopilot goes is decided by the program (Planner.cpp).
const $ = id => document.getElementById(id)
const token = document.querySelector('meta[name=token]').content
const canvas = $('canvas'), chart = $('profile')

let options = null, world = '', land = null, picture = null     // the open land
let points = []            // { at: [x, y, z], routed, range }; the first is the start
let id = '', dirty = false // the file that is edited
let plan = null, planned = '', planning = 0
let chosen = -1, hover = null, drag = null, marked = null
let past = [], future = [], typing = ''
const view = { x: 0, y: 0, scale: 0.1 } // the middle, and pixels per metre

async function ask(what, body) {
  let answer
  try {
    answer = await fetch('/api/' + what, { method: body ? 'POST' : 'GET', headers: { 'X-Token': token }, body: body && JSON.stringify(body) })
  } catch { throw new Error('The course builder is not running any more. Start it again, but keep this page open to see your course.') }
  if (/^(picture|tile)\//.test(what) && answer.ok) return answer.blob()
  const json = await answer.json()
  if (!answer.ok) throw new Error(json.problem)
  return json
}
const wait = ms => new Promise(done => setTimeout(done, ms))
let clearing = 0
function notice(text, bad = false, stays = false) {
  clearTimeout(clearing)
  $('notice').textContent = text
  $('notice').classList.toggle('bad', bad)
  if (text && !stays) clearing = setTimeout(() => notice(''), 6000)
}
const failed = error => notice(error.message, true)

// --- units -----------------------------------------------------------------------------
const distance = m => options.imperial ? (m / 1609.344).toFixed(2) + ' mi' : (m / 1000).toFixed(2) + ' km'
const height = m => options.imperial ? Math.round(m / 0.3048) + ' ft' : Math.round(m) + ' m'
const duration = s => { s = Math.round(s); const h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60, two = n => String(n).padStart(2, '0'); return h ? `${h}:${two(m)}:${two(s % 60)}` : `${m}:${two(s % 60)}` }
const mph = () => (parseFloat($('mph').value) || (options.imperial ? 3 : 5)) / (options.imperial ? 1 : 1.609344)

// --- the course ------------------------------------------------------------------------
const state = () => JSON.stringify({ points, name: $('name').value, description: $('description').value })
/// Call before every change. what: changes of the same kind right after each other are one step.
function change(what = '') {
  if (!what || what !== typing) { past.push(state()); future = []; if (past.length > 200) past.shift() }
  typing = what
  dirty = true
}
function put(saved) {
  const s = JSON.parse(saved)
  points = s.points; $('name').value = s.name; $('description').value = s.description
  chosen = Math.min(chosen, points.length - 1); typing = ''; dirty = true
  changed()
}
function undo() { if (past.length) { future.push(state()); put(past.pop()) } }
function redo() { if (future.length) { past.push(state()); put(future.pop()) } }
const course = () => ({ name: $('name').value, description: $('description').value, world, start: points[0].at, points: points.slice(1) })

function show(c, file) {
  points = c ? [{ at: c.start, routed: true, range: 20 }, ...c.points] : []
  $('name').value = c ? c.name : ''; $('description').value = c ? c.description : ''
  notice('')
  id = file; past = []; future = []; typing = ''; dirty = false; chosen = -1
  changed()
}
function changed() { list(); draw(); replan() }

async function replan() {
  buttons()
  if (points.length < 2 || !land) { plan = null; planned = ''; planning++; figures(); draw(); return }
  const mine = ++planning, wanted = JSON.stringify(points.map(p => [p.at, p.routed, p.range]))
  try {
    const answer = await ask('plan', { ...course(), direct: $('walk').value === 'direct', mph: mph() })
    if (mine !== planning) return
    plan = answer; planned = wanted
    figures(); list(); draw()
  } catch (error) { if (mine === planning) failed(error) }
}
function buttons() {
  $('undo').disabled = !past.length; $('redo').disabled = !future.length
  $('loop').disabled = $('back').disabled = points.length < 2 || closed()
  $('save').disabled = points.length < 2
  $('help').hidden = points.length > 2
  document.title = (dirty ? '• ' : '') + ($('name').value || options.title)
}
const closed = () => points.length > 2 && String(points[0].at) === String(points.at(-1).at)

// One change after the other, as each asks the program where the point goes.
let work = Promise.resolve()
const then = job => work = work.then(job).catch(error => { failed(error); draw() })
/// height: of the waypoints beside it, as there may be streets above each other.
const snap = (at, exact, height) => {
  const from = points.length ? points[0].at : null
  return ask('snap', { world, x: at[0], y: at[1], exact, from, height }).then(s => {
    if (!s.at) notice('There is no ' + options.way + ' or path near there. Hold Alt to place it exactly there.', true)
    else if (!s.connected) notice('Nobody can walk there from the start.', true)
    return s.at
  })
}
const place = (at, exact, index, isNew) => then(async () => {
  const height = (isNew ? points[index - 1] : points[index])?.at[2] ?? null
  const from = index === 0 && !isNew ? points.splice(0, 1) : null // the start need not be within reach of itself
  let to
  try { to = await snap(at, exact, height) } finally { if (from) points.unshift(...from) }
  if (!to) return draw()
  change()
  if (isNew) points.splice(index, 0, { at: to, routed: isNew.routed ?? true, range: 20 })
  else points[index].at = to
  chosen = index
  changed()
})
function remove(index) {
  if (index < 0 || index >= points.length) return
  change()
  points.splice(index, 1)
  chosen = Math.min(index, points.length - 1)
  changed()
}

// --- the map ---------------------------------------------------------------------------
const size = () => [canvas.clientWidth, canvas.clientHeight]
const toScreen = at => { const [w, h] = size(); return [w / 2 + (at[0] - view.x) * view.scale, h / 2 - (at[1] - view.y) * view.scale] }
const toLand = (x, y) => { const [w, h] = size(); return [view.x + (x - w / 2) / view.scale, view.y - (y - h / 2) / view.scale] }

let drawing = false
function draw() { if (!drawing) { drawing = true; requestAnimationFrame(() => { drawing = false; paint(); paintChart() }) } }
function sharp(c) {
  const by = devicePixelRatio || 1, w = Math.round(c.clientWidth * by), h = Math.round(c.clientHeight * by)
  if (c.width !== w || c.height !== h) { c.width = w; c.height = h }
  const g = c.getContext('2d')
  g.setTransform(by, 0, 0, by, 0, 0)
  g.clearRect(0, 0, w, h)
  return g
}
function paint() {
  const g = sharp(canvas), [w, h] = size()
  if (!land || !picture) return
  const [x, y] = toScreen([-land.reach, land.reach]), side = land.reach * 2 * view.scale
  g.imageSmoothingQuality = 'high'
  g.drawImage(picture, x, y, side, side)

  paintTiles(g, w, h)

  // Names, unless they would cover each other or the course.
  g.font = '600 13px "Segoe UI", sans-serif'
  g.lineJoin = 'round'
  const taken = points.map(p => { const [a, b] = toScreen(p.at); return [a - 12, b - 12, a + 12, b + 12] })
  for (const p of land.places) {
    const [a, b] = toScreen(p.at)
    if (a < -100 || b < -20 || a > w + 100 || b > h + 20) continue
    g.fillStyle = '#23302a'; g.strokeStyle = '#f7f2df'; g.lineWidth = 1.5
    g.beginPath(); g.rect(a - 3, b - 3, 6, 6); g.fill(); g.stroke()
    const wide = g.measureText(p.name).width, box = [a + 6, b - 9, a + 12 + wide, b + 9]
    if (taken.some(t => t[0] < box[2] && t[2] > box[0] && t[1] < box[3] && t[3] > box[1])) continue
    taken.push(box)
    g.lineWidth = 3.5; g.strokeStyle = '#f7f2dfd8'
    g.strokeText(p.name, a + 8, b + 4.5); g.fillText(p.name, a + 8, b + 4.5)
  }

  // The way.
  const fresh = planned === JSON.stringify(points.map(p => [p.at, p.routed, p.range]))
  for (let i = 1; i < points.length; i++) {
    const leg = fresh && plan ? plan.legs[i - 1] : null, line = leg ? leg.line : [points[i - 1].at, points[i].at]
    const trace = () => { g.beginPath(); line.forEach((p, n) => { const [a, b] = toScreen(p); n ? g.lineTo(a, b) : g.moveTo(a, b) }) }
    g.lineCap = 'round'
    g.setLineDash([]); g.strokeStyle = '#fffbea'; g.lineWidth = 7; trace(); g.stroke()
    g.strokeStyle = leg?.problem ? '#ff3b1f' : leg?.warning ? '#a85d00' : '#1c4fa0'; g.lineWidth = 3.5
    if (!leg || leg.problem || !points[i].routed) g.setLineDash([7, 7])
    trace(); g.stroke()
    g.setLineDash([])
  }
  const dot = (at, text, colour, large) => {
    const [a, b] = toScreen(at)
    g.beginPath(); g.arc(a, b, large ? 12 : 9.5, 0, 7); g.fillStyle = colour; g.fill()
    g.strokeStyle = '#fffbea'; g.lineWidth = 2; g.stroke()
    g.fillStyle = '#fff'; g.font = '600 11px "Segoe UI", sans-serif'; g.textAlign = 'center'; g.fillText(text, a, b + 4); g.textAlign = 'left'
  }
  for (let i = points.length - 1; i >= 0; i--) {
    if (closed() && i === points.length - 1 && drag?.index !== i) continue // under the start
    const at = drag?.kind === 'point' && drag.index === i && drag.moved ? drag.at : points[i].at
    dot(at, i ? String(i) : 'S', i ? '#1c4fa0' : '#23702f', i === chosen)
  }
  if (drag?.kind === 'leg' && drag.moved) dot(drag.at, '+', '#1c4fa0', true)
  if (hover && !drag) dot(hover, '+', '#1c4fa0aa')
  if (marked !== null && plan?.profile.length) dot(plan.profile[marked].slice(1), '', '#d9a441')
}

// Close up, the parts in view in all the detail that the game has, over the picture of the whole land.
let tiles = new Map(), fetching = 0 // by "x/y": a picture, 'coming', or null if there is none
function paintTiles(g, w, h) {
  if (view.scale * (devicePixelRatio || 1) * land.finest < 1.1) return
  const side = land.reach * 2 / land.tiles, [x0, y0] = toLand(0, h), [x1, y1] = toLand(w, 0), of = v => Math.max(0, Math.min(land.tiles - 1, Math.floor((v + land.reach) / side)))
  const missing = []
  for (let x = of(x0); x <= of(x1); x++) for (let y = of(y0); y <= of(y1); y++) {
    const name = x + '/' + y, tile = tiles.get(name), west = x * side - land.reach, south = y * side - land.reach
    if (tile === undefined) missing.push({ name, far: Math.hypot(west + side / 2 - view.x, south + side / 2 - view.y) })
    if (!tile || tile === 'coming') continue
    tiles.delete(name); tiles.set(name, tile) // the oldest ones come first
    const [a, b] = toScreen([west, south + side]).map(Math.round), [c, d] = toScreen([west + side, south]).map(Math.round)
    g.drawImage(tile, a, b, c - a, d - b)
  }
  for (const [name, tile] of tiles) { if (tiles.size <= 150) break; if (tile !== 'coming') { tile?.close(); tiles.delete(name) } }
  missing.sort((a, b) => a.far - b.far)
  for (const { name } of missing) {
    if (fetching >= 5) break // the others when these are there, if they are still in view
    const mine = tiles
    fetching++
    mine.set(name, 'coming')
    ask(`tile/${$('look').value}/${world}/${name}`).then(createImageBitmap).catch(() => null).then(tile => { fetching--; mine.set(name, tile); draw() })
  }
}

function pointAt(x, y) {
  let best = -1, near = 14
  points.forEach((p, i) => { const [a, b] = toScreen(p.at), d = Math.hypot(a - x, b - y); if (d < near) near = d, best = i })
  return best
}
/// The leg under the mouse, and where on it.
function legAt(x, y) {
  let best = null, near = 8
  plan?.legs.forEach((leg, i) => {
    for (let n = 1; n < leg.line.length; n++) {
      const [ax, ay] = toScreen(leg.line[n - 1]), [bx, by] = toScreen(leg.line[n]), dx = bx - ax, dy = by - ay
      const t = Math.max(0, Math.min(1, ((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy || 1))), d = Math.hypot(ax + dx * t - x, ay + dy * t - y)
      if (d < near) near = d, best = { leg: i, at: toLand(ax + dx * t, ay + dy * t) }
    }
  })
  return best && best.leg < points.length - 1 ? best : null // the plan may be older than the points
}
const mouse = e => { const box = canvas.getBoundingClientRect(); return [e.clientX - box.left, e.clientY - box.top] }

canvas.addEventListener('pointerdown', e => {
  if (e.button > 1 || !land || drag) return
  canvas.setPointerCapture(e.pointerId)
  canvas.focus({ preventScroll: true })
  const [x, y] = mouse(e), index = e.button ? -1 : pointAt(x, y), leg = e.button || index >= 0 ? null : legAt(x, y)
  drag = { kind: index >= 0 ? 'point' : leg ? 'leg' : 'map', index: index >= 0 ? index : leg ? leg.leg + 1 : -1, x, y, from: { ...view }, moved: false, button: e.button }
  hover = null
})
canvas.addEventListener('pointermove', e => {
  const [x, y] = mouse(e)
  if (!drag) {
    const index = pointAt(x, y), leg = index < 0 ? legAt(x, y) : null
    hover = leg?.at ?? null
    canvas.style.cursor = index >= 0 || leg ? 'grab' : 'crosshair'
    return draw()
  }
  if (Math.hypot(x - drag.x, y - drag.y) > 4) drag.moved = true
  if (!drag.moved) return
  canvas.style.cursor = 'grabbing'
  if (drag.kind === 'map') { view.x = drag.from.x - (x - drag.x) / view.scale; view.y = drag.from.y + (y - drag.y) / view.scale }
  else drag.at = toLand(x, y)
  draw()
})
canvas.addEventListener('pointerup', e => {
  const d = drag, [x, y] = mouse(e), at = toLand(x, y)
  drag = null
  canvas.style.cursor = 'crosshair'
  if (!d) return
  if (d.moved) {
    if (d.kind === 'point') place(at, e.altKey, d.index)
    if (d.kind === 'leg') place(at, e.altKey, d.index, { routed: points[d.index].routed })
  } else if (d.kind === 'point') { chosen = d.index; list(true); draw() }
  else if (!d.button) place(at, e.altKey, d.kind === 'leg' ? d.index : points.length, {})
  draw()
})
canvas.addEventListener('pointercancel', () => { drag = null; draw() })
canvas.addEventListener('pointerleave', () => { if (!drag) { hover = null; draw() } })
canvas.addEventListener('wheel', e => { e.preventDefault(); zoom(Math.exp(-e.deltaY * (e.deltaMode ? 0.05 : 0.0015)), ...mouse(e)) }, { passive: false })
function zoom(by, x = size()[0] / 2, y = size()[1] / 2) {
  const at = toLand(x, y)
  view.scale = Math.max(0.02, Math.min(8, view.scale * by))
  const now = toLand(x, y)
  view.x += at[0] - now[0]; view.y += at[1] - now[1]
  draw()
}
function fit(all) {
  const [w, h] = size()
  if (!all.length) all = [[-land.reach, -land.reach], [land.reach, land.reach]]
  const xs = all.map(p => p[0]), ys = all.map(p => p[1]), x0 = Math.min(...xs), x1 = Math.max(...xs), y0 = Math.min(...ys), y1 = Math.max(...ys)
  view.x = (x0 + x1) / 2; view.y = (y0 + y1) / 2
  view.scale = Math.min(2, (w - 80) / Math.max(x1 - x0, 1), (h - 80) / Math.max(y1 - y0, 1))
  draw()
}
const fitCourse = () => fit(points.map(p => p.at))
/// The part of the land that people live in.
const fitPlaces = () => fit(land.places.map(p => p.at))

// --- the list and the figures ----------------------------------------------------------
function near(at) {
  let best = null, metres = 120
  for (const p of land?.places ?? []) { const d = Math.hypot(p.at[0] - at[0], p.at[1] - at[1]); if (d < metres) metres = d, best = p.name }
  return best
}
function make(kind, words = {}, ...inside) { const e = Object.assign(document.createElement(kind), words); e.append(...inside); return e }
function list(scroll) {
  let gone = 0
  $('points').replaceChildren(...points.map((p, i) => {
    const leg = i && plan && plan.legs.length === points.length - 1 ? plan.legs[i - 1] : null
    if (leg) gone += leg.metres
    const name = near(p.at), item = make('li', { className: i === chosen ? 'chosen' : '' })
    const title = make('button', { className: 'title', textContent: (i ? `${i}.` : 'Start:') + ' ' + (name ?? (i ? 'Waypoint' : 'here')), onclick() { chosen = i; view.x = p.at[0]; view.y = p.at[1]; list(); draw() } })
    item.append(make('div', { className: 'row' }, title, make('span', { className: 'far', textContent: leg ? distance(gone) : '' })))
    if (leg?.problem) item.append(make('p', { className: 'bad', textContent: 'The autopilot cannot get here: ' + leg.problem + '.' }))
    if (leg?.warning) item.append(make('p', { className: 'warn', textContent: 'This part ' + leg.warning + '.' }))
    if (i === chosen) {
      const more = make('div', { className: 'row more' })
      if (i) {
        const how = make('select', { ariaLabel: 'How to get here', onchange() { change(); p.routed = how.value === 'road'; changed() } }, make('option', { value: 'road', textContent: options.usual }), make('option', { value: 'straight', textContent: 'Straight' }))
        how.value = p.routed ? 'road' : 'straight'
        const range = make('input', { type: 'number', min: 5, max: 200, value: p.range, onchange() { change(); p.range = Math.max(5, Math.min(200, parseFloat(range.value) || 20)); changed() } })
        more.append(how, make('label', { title: 'How near counts as reached' }, 'within ', range, ' m'))
      }
      if (options.levels) more.append(levelOf(p, i))
      more.append(make('button', { textContent: 'Remove', onclick() { remove(i) } }))
      item.append(more)
    }
    return item
  }))
  if (scroll) $('points').children[chosen]?.scrollIntoView({ block: 'nearest' })
}
/// Lets one choose between the streets that lie above each other there.
function levelOf(p, i) {
  const box = make('label', { hidden: true }), key = [world, p.at, i ? points[0].at : ''].join()
  const fill = levels => {
    if (levels.length < 2) return
    const now = levels.reduce((best, l) => Math.abs(l[2] - p.at[2]) < Math.abs(best[2] - p.at[2]) ? l : best)
    const which = make('select', { onchange() { change(); p.at = levels[which.value]; changed() } }, ...levels.map((l, n) => make('option', { value: n, textContent: height(l[2]) })))
    which.value = levels.indexOf(now)
    box.replaceChildren('at ', which); box.hidden = false; box.title = 'Streets lie above each other here: the height of the one you mean'
  }
  if (levelsAt.key === key) fill(levelsAt.levels)
  else ask('levels', { world, at: p.at, from: i ? points[0].at : null }).then(a => { levelsAt = { key, levels: a.levels }; fill(a.levels) }).catch(() => {})
  return box
}
let levelsAt = {}
function figures() {
  const has = plan && points.length > 1
  $('metres').textContent = has ? distance(plan.metres) : '–'
  $('belt').textContent = has ? distance(plan.beltMetres) : '–'
  $('time').textContent = has ? duration(plan.seconds) : '–'
  $('climb').textContent = has ? height(plan.climb) : '–'
  $('steepest').textContent = has ? plan.steepest.toFixed(1) + '%' : '–'
  if (!has) marked = null
}
const Left = 48, Top = 22, Bottom = 20
function paintChart() {
  const g = sharp(chart), w = chart.clientWidth, h = chart.clientHeight, all = plan?.profile ?? []
  $('reading').textContent = ''
  if (all.length < 2) return
  let low = Math.min(...all.map(p => p[3])), high = Math.max(...all.map(p => p[3]))
  if (high - low < 20) { const middle = (high + low) / 2; low = middle - 10; high = middle + 10 } // a flat road looks flat
  const x = m => Left + (w - Left - 12) * m / plan.metres, y = z => Top + (h - Top - Bottom) * (high - z) / (high - low)
  g.font = '12px "Segoe UI", sans-serif'; g.fillStyle = '#aeb3a4'; g.strokeStyle = '#434a40'; g.lineWidth = 1
  for (const z of [low, high]) { g.beginPath(); g.moveTo(Left, y(z)); g.lineTo(w - 12, y(z)); g.stroke(); g.textAlign = 'right'; g.fillText(height(z), Left - 6, y(z) + 4) }
  g.textAlign = 'left'; g.fillText('0', Left, h - 5); g.textAlign = 'right'; g.fillText(distance(plan.metres), w - 12, h - 5)
  g.beginPath(); all.forEach((p, i) => i ? g.lineTo(x(p[0]), y(p[3])) : g.moveTo(x(p[0]), y(p[3])))
  g.strokeStyle = '#d9a441'; g.lineWidth = 2; g.lineJoin = 'round'; g.stroke()
  g.lineTo(x(plan.metres), h - Bottom); g.lineTo(Left, h - Bottom); g.fillStyle = '#d9a44126'; g.fill()
  if (marked === null || !all[marked]) return
  const p = all[marked]
  g.strokeStyle = '#eceadf'; g.lineWidth = 1; g.beginPath(); g.moveTo(x(p[0]), Top); g.lineTo(x(p[0]), h - Bottom); g.stroke()
  g.beginPath(); g.arc(x(p[0]), y(p[3]), 4, 0, 7); g.fillStyle = '#eceadf'; g.fill()
  $('reading').textContent = `${distance(p[0])}, ${height(p[3])} high`
}
chart.addEventListener('pointermove', e => {
  if (!plan?.profile.length) return
  const part = (e.offsetX - Left) / (chart.clientWidth - Left - 12)
  marked = Math.round(Math.max(0, Math.min(1, part)) * (plan.profile.length - 1))
  draw()
})
chart.addEventListener('pointerleave', () => { marked = null; draw() })

// --- opening and saving ----------------------------------------------------------------
function sure(text, yes) {
  const box = $('ask')
  box.querySelector('p').textContent = text
  box.querySelector('.main').textContent = yes
  box.returnValue = 'no'
  box.showModal()
  return new Promise(done => box.addEventListener('close', () => done(box.returnValue === 'yes'), { once: true }))
}
const leave = async () => !dirty || !points.length || await sure('Your changes to this course are not saved.', 'Discard changes')

let going = 0
async function go(to) {
  const mine = ++going
  world = to; land = null; picture = null; plan = null; tiles = new Map()
  $('land').value = to
  $('search').value = ''
  draw()
  notice('Reading the map from the game’s files. That can take half a minute.', false, true)
  let answer
  while ((answer = await ask('world/' + to)).state === 'loading') { await wait(300); if (mine !== going) return false }
  if (answer.state !== 'ready') throw new Error('The map could not be read from the game’s files.')
  const look = $('look').value
  $('look').replaceChildren(...answer.looks.map(l => make('option', { value: l.id, textContent: l.name })))
  if (answer.looks.some(l => l.id === look)) $('look').value = look
  $('look').parentElement.hidden = answer.looks.length < 2
  const image = await createImageBitmap(await ask(`picture/${$('look').value}/${to}`))
  if (mine !== going) return false
  land = answer; picture = image
  notice('')
  fitPlaces()
  return true
}
async function openCourse(c, file) {
  $('courses').close()
  if (!await leave()) return
  show(null, '')
  if (c.world !== world || !land) if (!await go(c.world)) return
  show(c, file)
  if (!file) { dirty = true; buttons() }
  fitCourse()
}
async function fillCourses() {
  const mine = (await ask('courses')).courses
  const entry = (c, file, ...more) => make('li', {}, make('button', { onclick: () => openCourse(c, file).catch(failed) }, c.name, make('small', { textContent: file && options.worlds.length > 1 ? options.worlds.find(w => w.id === c.world)?.name ?? c.world : c.description })), ...more)
  $('mine').replaceChildren(...mine.map(m => entry(m.course, m.id, make('button', {
    textContent: 'Delete', async onclick() {
      if (!await sure(`Move “${m.course.name}” to the Recycle Bin?`, 'Delete')) return
      try { await ask('delete', { id: m.id }); if (id === m.id) { id = ''; dirty = true; buttons() } await fillCourses() } catch (error) { $('courses').close(); failed(error) }
    }
  }))))
  if (!mine.length) $('mine').append(make('li', { className: 'hint', textContent: 'None yet. Saved courses show up here and in the game’s Courses menu.' }))
  return mine
}
$('open').onclick = async () => {
  try {
    const mine = await fillCourses(), here = world
    $('where').textContent = options.worlds.length > 1 ? ', in ' + $('land').selectedOptions[0].textContent : ''
    $('tours').replaceChildren(make('li', { className: 'hint', textContent: 'Looking for good ways…' }))
    $('courses').showModal()
    let answer
    while ((answer = await ask('tours/' + here)).state === 'loading') { await wait(500); if (!$('courses').open || world !== here) return }
    const used = new Set(mine.map(m => m.course.name.toLowerCase()))
    const own = name => { let mine = 'My ' + name, n = 2; while (used.has(mine.toLowerCase())) mine = `My ${name} (${n++})`; return mine }
    $('tours').replaceChildren(...(answer.courses ?? []).map(c => make('li', {}, make('button', { onclick: () => openCourse({ ...c, name: own(c.name) }, '').catch(failed) }, c.name, make('small', { textContent: c.description })))))
    if (!answer.courses?.length) $('tours').append(make('li', { className: 'hint', textContent: 'None.' }))
  } catch (error) { $('courses').close(); failed(error) }
}
$('save').onclick = () => then(async () => {
  if (points.length < 2) return
  if (!$('name').value.trim()) { $('name').focus(); return notice('Give the course a name.', true) }
  await replan()
  if (plan?.legs.some(l => l.problem) && !await sure('The autopilot cannot walk all of this course. The red parts say why.', 'Save anyway')) return
  const saving = state()
  id = (await ask('save', { id, course: course() })).id
  if (saving === state()) dirty = false
  typing = ''
  buttons()
  notice('Saved. In the game, open Courses in the mod’s menu.')
})
$('new').onclick = async () => { if (await leave()) { show(null, ''); canvas.focus() } }
$('land').onchange = async () => {
  const to = $('land').value
  $('land').value = world
  if (points.length && !await leave()) return
  show(null, '')
  go(to).catch(failed)
}

// --- the rest --------------------------------------------------------------------------
$('undo').onclick = undo; $('redo').onclick = redo
$('loop').onclick = () => then(() => { change(); points.push({ at: points[0].at, routed: true, range: 20 }); chosen = -1; changed() })
$('back').onclick = () => then(() => {
  change()
  // The way to each waypoint is now the way from it.
  for (let i = points.length - 1; i > 0; i--) points.push({ at: points[i - 1].at, routed: points[i].routed, range: points[i - 1].range })
  chosen = -1
  changed()
})
for (const field of ['name', 'description']) {
  let before = ''
  $(field).addEventListener('beforeinput', () => { before = state() })
  $(field).addEventListener('input', () => { if (typing !== field) { past.push(before); future = [] } typing = field; dirty = true; buttons() })
  $(field).addEventListener('blur', () => { typing = '' })
}
$('look').onchange = async () => {
  const to = world
  try {
    const image = await createImageBitmap(await ask(`picture/${$('look').value}/${to}`))
    if (to === world && land) { picture = image; tiles = new Map(); draw() }
  } catch (error) { failed(error) }
}
$('walk').onchange = $('mph').onchange = replan
$('in').onclick = () => zoom(1.5); $('out').onclick = () => zoom(1 / 1.5); $('fit').onclick = () => land && (points.length ? fitCourse() : fitPlaces())

let listed = [], at = 0
function find() {
  const words = $('search').value.trim().toLowerCase()
  listed = words && land ? land.places.filter(p => p.name.toLowerCase().includes(words)).slice(0, 30) : []
  at = 0
  $('found').hidden = !listed.length
  $('search').setAttribute('aria-expanded', String(!!listed.length))
  $('found').replaceChildren(...listed.map((p, i) => make('li', { role: 'option', textContent: p.name, ariaSelected: String(i === at), onpointerdown(e) { e.preventDefault(); goTo(p) } })))
}
function goTo(p) { view.x = p.at[0]; view.y = p.at[1]; view.scale = Math.max(view.scale, 0.6); $('found').hidden = true; $('search').value = p.name; $('search').setAttribute('aria-expanded', 'false'); draw() }
$('search').oninput = $('search').onfocus = find
$('search').onblur = () => { $('found').hidden = true }
$('search').onkeydown = e => {
  if (e.key === 'Enter' && listed[at]) goTo(listed[at])
  if (e.key === 'Escape') $('found').hidden = true
  if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
    e.preventDefault()
    at = Math.max(0, Math.min(listed.length - 1, at + (e.key === 'ArrowDown' ? 1 : -1)));
    [...$('found').children].forEach((c, i) => { c.ariaSelected = String(i === at); if (i === at) c.scrollIntoView({ block: 'nearest' }) })
  }
}
addEventListener('keydown', e => {
  const writing = /^(INPUT|TEXTAREA|SELECT)$/.test(document.activeElement?.tagName), key = e.key.toLowerCase()
  if (document.querySelector('dialog[open]')) return
  if (e.ctrlKey && key === 's') { e.preventDefault(); $('save').click() }
  if (writing) return
  if (e.ctrlKey && key === 'z' && !e.shiftKey) { e.preventDefault(); undo() }
  if (e.ctrlKey && (key === 'y' || (key === 'z' && e.shiftKey))) { e.preventDefault(); redo() }
  if (key === 'delete' || key === 'backspace') { e.preventDefault(); remove(chosen) }
  if (key === 'alt') e.preventDefault() // otherwise the browser's menu takes the keyboard
})
addEventListener('beforeunload', e => { if (dirty && points.length) e.preventDefault() })
new ResizeObserver(draw).observe($('map'))
new ResizeObserver(draw).observe($('chart'))

;(async () => {
  options = await ask('start')
  $('worldWord').textContent = options.worldWord
  $('land').append(...options.worlds.map(w => make('option', { value: w.id, textContent: w.name })))
  $('worlds').hidden = options.worlds.length < 2
  $('search').placeholder = options.signWord
  $('walk').options[0].textContent = options.usual; $('way').textContent = options.way
  $('walk').value = options.direct ? 'direct' : 'usual'
  $('unit').textContent = options.imperial ? 'mph' : 'km/h'
  $('mph').value = options.imperial ? 3 : 5
  buttons()
  await go(options.worlds[0].id)
})().catch(failed)
