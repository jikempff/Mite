// Downloads: mesh and curves as OBJ, curves as DXF, the lath patterns as SVG and
// the view with its legend as PNG.

function download(name, blob) {
  const a = document.createElement('a');
  a.href = URL.createObjectURL(blob);
  a.download = name;
  document.body.appendChild(a);
  a.click();
  setTimeout(() => { URL.revokeObjectURL(a.href); a.remove(); }, 500);
}

export function meshToOBJ(vertices, triangles, name = 'mite-mesh', scale = 1) {
  const out = [`# Mite ${name}`, `o ${name}`];
  for (let i = 0; i < vertices.length; i += 3) out.push(`v ${vertices[i] * scale} ${vertices[i + 1] * scale} ${vertices[i + 2] * scale}`);
  for (let i = 0; i < triangles.length; i += 3) out.push(`f ${triangles[i] + 1} ${triangles[i + 1] + 1} ${triangles[i + 2] + 1}`);
  return out.join('\n') + '\n';
}

/** Curves by layer, `layers` = [{ name, curves }], every point times `scale`. */
export function curvesToOBJ(layers, scale = 1) {
  const out = ['# Mite curve families as polylines (l records)'];
  let base = 1;
  for (const { name, curves } of layers) curves.forEach((pts, k) => {
    out.push(`o ${name}_${String(k).padStart(3, '0')}`);
    for (const p of pts) out.push(`v ${p[0] * scale} ${p[1] * scale} ${p[2] * scale}`);
    out.push('l ' + pts.map((_, i) => base + i).join(' '));
    base += pts.length;
  });
  return out.join('\n') + '\n';
}

/** The same as 3D polylines in a DXF R12, the version every CAD program reads: one layer per family, `layers[].aci` its colour. */
export function curvesToDXF(layers, scale = 1, metres = true) {
  const out = [], put = (...pairs) => { for (let i = 0; i < pairs.length; i += 2) out.push(String(pairs[i]), String(pairs[i + 1])); };
  const at = (p) => { for (let k = 0; k < 3; k++) put(10 * (k + 1), (p[k] * scale).toFixed(6)); };
  put(0, 'SECTION', 2, 'HEADER', 9, '$ACADVER', 1, 'AC1009', 9, '$INSUNITS', 70, metres ? 6 : 0, 0, 'ENDSEC');
  put(0, 'SECTION', 2, 'TABLES', 0, 'TABLE', 2, 'LTYPE', 70, 1, 0, 'LTYPE', 2, 'CONTINUOUS', 70, 0, 3, 'Solid line', 72, 65, 73, 0, 40, '0.0', 0, 'ENDTAB');
  put(0, 'TABLE', 2, 'LAYER', 70, layers.length);
  for (const { name, aci } of layers) put(0, 'LAYER', 2, name, 70, 0, 62, aci || 7, 6, 'CONTINUOUS');
  put(0, 'ENDTAB', 0, 'ENDSEC', 0, 'SECTION', 2, 'ENTITIES');
  for (const { name, curves } of layers) for (const pts of curves) {
    put(0, 'POLYLINE', 8, name, 66, 1, 10, '0.0', 20, '0.0', 30, '0.0', 70, 8);
    for (const p of pts) { put(0, 'VERTEX', 8, name); at(p); put(70, 32); }
    put(0, 'SEQEND', 8, name);
  }
  put(0, 'ENDSEC', 0, 'EOF');
  return out.join('\r\n') + '\r\n';
}

/**
 * Unrolled laths at 1 : 1, one under the other, in the kit's colours: red cuts, blue engraves the axis and the name.
 * A blue line across marks where another lath crosses, with that lath's name beside it.
 * `laths` = [{ id, name, unrollA, unrollB, unrollCenter, marks (joints.js) }]; `mm` = millimetres per model unit; `width` of the laths in mm.
 */
export function patternsToSVG(laths, mm, width) {
  const gap = 10, text = 16, f = (x) => x.toFixed(2), small = Math.min(12, 0.25 * width);
  let y = gap, wide = 0, body = '';
  for (const lath of laths) {
    const pts = [...lath.unrollA, ...lath.unrollB], xs = pts.map((p) => p[0]), ys = pts.map((p) => p[1]);
    const x0 = Math.min(...xs), top = Math.max(...ys), w = (Math.max(...xs) - x0) * mm, h = (top - Math.min(...ys)) * mm;
    y += text + 4; // the name stands over its strip, never in the way of the cut
    const at = y, P = ([a, b]) => `${f(gap + (a - x0) * mm)},${f(at + (top - b) * mm)}`;
    body += `  <g id="${lath.id}">\n    <text x="${gap}" y="${f(at - 4)}" font-size="${text}" font-family="Helvetica, Arial, sans-serif" fill="#0000ff">${lath.name}</text>\n` +
      `    <polygon points="${[...lath.unrollA, ...[...lath.unrollB].reverse()].map(P).join(' ')}" fill="none" stroke="#ff0000" stroke-width="0.1"/>\n` +
      `    <polyline points="${lath.unrollCenter.map(P).join(' ')}" fill="none" stroke="#0000ff" stroke-width="0.1"/>\n`;
    const taken = [-Infinity, -Infinity]; // how far names reach, above the axis and below it
    for (const m of lath.marks || []) {
      const deg = -Math.atan2(m.axis[1], m.axis[0]) * 180 / Math.PI, [tx, ty] = P(m.at).split(',');
      for (const l of m.lines) body += `    <polyline class="joint" points="${l.map(P).join(' ')}" fill="none" stroke="#0000ff" stroke-width="0.1"/>\n`;
      // just after the line, clear of the axis: in the upper half of the strip, or the lower one where the name before is in the way
      const name = m.others.join(' + '), from = m.s * mm + 0.25 * small, row = from >= taken[0] ? 0 : from >= taken[1] ? 1 : taken[0] <= taken[1] ? 0 : 1, start = Math.max(from, taken[row]);
      taken[row] = start + (0.62 * name.length + 0.3) * small;
      body += `    <text class="joint" transform="translate(${tx} ${ty}) rotate(${f(deg)})" x="${f(start - m.s * mm)}" y="${f((row ? 1 : -0.25) * small)}" font-size="${f(small)}" font-family="Helvetica, Arial, sans-serif" fill="#0000ff">${name}</text>\n`;
    }
    body += '  </g>\n';
    y += h + gap; wide = Math.max(wide, w);
  }
  wide += 2 * gap;
  return `<?xml version="1.0" encoding="UTF-8"?>
<svg xmlns="http://www.w3.org/2000/svg" width="${f(wide)}mm" height="${f(y)}mm" viewBox="0 0 ${f(wide)} ${f(y)}">
${body}</svg>
`;
}

/**
 * The picture with what is needed to read it: the page colour behind the model, and a strip under it with
 * the caption and the colour bars. `bars` = [{ title, lo, hi, stops: [[0…1, css]], ticks: [[0…1, label]] }].
 */
export async function pictureWithLegend(src, { caption, bars, ink, muted, paper, font, scale }) {
  const img = new Image(); img.src = src; await img.decode();
  const c = document.createElement('canvas'), g = c.getContext('2d');
  const w = img.width / scale, h = img.height / scale, pad = 14, barW = Math.min(240, w - 2 * pad - 70);
  const wrap = (text, room) => { // whole words, as many lines as they need
    const lines = ['']; g.font = `12px ${font}`;
    for (const word of text.split(' ')) { const t = `${lines[lines.length - 1]} ${word}`.trim(); if (g.measureText(t).width <= room || !lines[lines.length - 1]) lines[lines.length - 1] = t; else lines.push(word); }
    return lines;
  };
  const captions = wrap(caption, w - 2 * pad), rows = bars.map((b) => ({ ...b, lines: wrap(b.title, w - 2 * pad) }));
  const strip = pad + captions.length * 17 + rows.reduce((t, b) => t + 10 + b.lines.length * 17 + 26, 0) + pad;
  c.width = img.width; c.height = Math.round(img.height + strip * scale);
  g.fillStyle = paper; g.fillRect(0, 0, c.width, c.height); g.drawImage(img, 0, 0);
  g.setTransform(scale, 0, 0, scale, 0, 0); g.textBaseline = 'top'; g.font = `12px ${font}`;
  let y = h + pad;
  const line = (t, colour) => { g.fillStyle = colour; g.textAlign = 'left'; g.fillText(t, pad, y); y += 17; };
  for (const t of captions) line(t, ink);
  for (const b of rows) {
    y += 10; for (const t of b.lines) line(t, ink);
    g.fillStyle = muted; g.fillText(b.lo, pad, y - 1);
    const x = pad + Math.ceil(g.measureText(b.lo).width) + 8, grad = g.createLinearGradient(x, 0, x + barW, 0);
    for (const [t, colour] of b.stops) grad.addColorStop(t, colour);
    g.fillStyle = grad; g.fillRect(x, y + 1, barW, 9);
    g.fillStyle = muted; g.fillText(b.hi, x + barW + 8, y - 1);
    g.font = `10px ${font}`; g.textAlign = 'center';
    for (const [t, text] of b.ticks) { g.fillStyle = ink; g.fillRect(x + t * barW - 0.5, y - 1, 1, 13); g.fillStyle = muted; g.fillText(text, x + t * barW, y + 14); }
    g.font = `12px ${font}`; g.textAlign = 'left'; y += 26;
  }
  return c.toDataURL('image/png');
}

export const save = {
  text: (name, text, type = 'text/plain') => download(name, new Blob([text], { type })),
  png: (name, dataUrl) => { const a = document.createElement('a'); a.href = dataUrl; a.download = name; a.click(); },
};
