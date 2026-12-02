'use strict';
/* Veresiye defteri: müşteri kartları, tahsilat, döküm ve WhatsApp hatırlatma.
   Bakiye sunucuda hareketlerin toplamıdır; burada sadece gösterilir. Yetki kuralları sunucudadır, arayüz yalnız düğmeleri gizler. */

const PERM = { credit: 'VeresiyeYazar', collect: 'TahsilatAlir', balances: 'BakiyeGorur', overLimit: 'SinirAsar' };
const ENTRY_TR = { Acilis: 'Devir', Satis: 'Alışveriş', Tahsilat: 'Ödeme', SatisIptal: 'Satış iptali', Duzeltme: 'Düzeltme' };
const daysSince = iso => (iso ? daysBetween(iso, todayISO()) : null);

async function loadCustomers() {
  ui.customers = await api('GET', '/api/customers');
  return ui.customers;
}
const customerById = id => (ui.customers || []).find(c => c.id === Number(id));

/** Müşteri satırının uyarı durumu: sınır aşıldı mı, 30+ gündür ödeme yapmadı mı. */
function customerFlags(c) {
  const over = c.balance != null && c.creditLimit != null && c.balance > c.creditLimit;
  const since = daysSince(c.lastPaymentDate);
  const late = c.balance > 0 && daysSince(c.owingSince) >= 30; // son ödemeden (yoksa ilk kayıttan) bu yana
  return { over, late, since };
}

async function renderCustomers() {
  const list = await loadCustomers();
  const seeBal = can(PERM.balances);
  const q = (ui.custQuery || '').toLocaleLowerCase('tr');
  const rows = q ? list.filter(c => c.name.toLocaleLowerCase('tr').includes(q) || c.phone.includes(q)) : list;
  const owing = list.filter(c => c.balance > 0);
  const kpis = seeBal ? `<div class="kpis">
      ${kpi('Toplam alacak', money(sumBy(owing, c => c.balance)), `${num(owing.length)} borçlu müşteri`, 'pos')}
      ${kpi('Sınırı aşan', num(list.filter(c => customerFlags(c).over).length), 'Borcu sınırın üstünde')}
      ${kpi('30+ gündür ödemeyen', num(list.filter(c => customerFlags(c).late).length), 'Hatırlatma göndermeyi düşünün')}
    </div>` : '';
  return `
    <div class="toolbar"><input type="search" id="cust-search" class="search" placeholder="Ad ya da telefon ara…" value="${esc(ui.custQuery || '')}">
      <span class="spacer"></span><button class="btn primary" data-action="add-customer">+ Müşteri</button></div>
    ${kpis}
    <div class="card flush"><div class="table-wrap" id="cust-table">${customerTable(rows, seeBal)}</div></div>
    <p class="muted note">Veresiye satış, Satış ekranında ödeme türü "Veresiye" seçilerek yazılır. Bakiye; alışverişler, ödemeler, iptaller ve düzeltmelerin toplamıdır.
      "Hatırlat" telefonunuzda WhatsApp'ı hazır mesajla açar; mesajı siz gönderirsiniz.</p>`;
}

function customerTable(rows, seeBal) {
  if (!rows.length) return emptyState('Henüz müşteri yok. "+ Müşteri" ile ekleyin ya da satış ekranında veresiye yazarken ekleyin.');
  return `<table data-sort="customers">
    <thead><tr><th>Müşteri</th>${seeBal ? '<th class="r">Bakiye</th>' : ''}<th class="r">Sınır</th><th>Son alışveriş</th>${seeBal ? '<th>Son ödeme</th>' : ''}<th class="r">İşlem</th></tr></thead>
    <tbody>${rows.map(c => {
      const f = customerFlags(c);
      return `<tr class="${f.over || f.late ? 'warn-row' : ''}">
        <td data-v="${esc(c.name)}"><b>${esc(c.name)}</b><span class="sub">${esc(c.phone || 'Telefon yok')}</span></td>
        ${seeBal ? `<td class="r" data-v="${c.balance}"><b class="${c.balance > 0 ? 'neg' : c.balance < 0 ? 'pos' : ''}">${money(Math.abs(c.balance))}</b>${c.balance < 0 ? '<span class="sub">alacaklı</span>' : ''}</td>` : ''}
        <td class="r" data-v="${c.creditLimit ?? ''}">${c.creditLimit != null ? money(c.creditLimit) : '<span class="muted">Sınırsız</span>'}${f.over ? '<span class="sub warn-text">sınır aşıldı</span>' : ''}</td>
        <td data-v="${c.lastSaleDate || ''}">${c.lastSaleDate ? fmtDate(c.lastSaleDate) : '—'}</td>
        ${seeBal ? `<td data-v="${c.lastPaymentDate || ''}">${c.lastPaymentDate ? `${fmtDate(c.lastPaymentDate)}<span class="sub ${f.late ? 'warn-text' : ''}">${num(f.since)} gün önce</span>` : '<span class="muted">Yok</span>'}</td>` : ''}
        <td class="r actions"><div class="btn-row nowrap">
          ${can(PERM.collect) ? `<button class="btn sm" data-action="cust-pay" data-id="${c.id}">Tahsilat</button>` : ''}
          ${seeBal && c.balance > 0 ? reminderLink(c, 'btn sm') : ''}
          ${seeBal ? `<button class="btn sm" data-action="cust-statement" data-id="${c.id}">Döküm</button>` : ''}
          ${isOwner() ? iconBtn('edit-customer', c.id, ICON.edit, 'Düzenle') : ''}
        </div></td>
      </tr>`;
    }).join('')}</tbody></table>`;
}

/** WhatsApp bağlantısı (wa.me): mesajı dükkan sahibi kendi telefonundan gönderir. */
function waLink(number, text) { return `https://wa.me/${number}?text=${encodeURIComponent(text)}`; }

function reminderText(c) {
  const last = c.lastPaymentDate ? fmtDate(c.lastPaymentDate) : 'yok';
  return `Merhaba ${c.name}, ${state.settings.shopName} veresiye hesabınızda ${fmtDate(todayISO())} itibarıyla ${money(c.balance)} borç görünüyor. Son ödemeniz: ${last}. İyi günler dileriz.`;
}

function reminderLink(c, cls) {
  if (!c.whatsAppNumber) return `<button class="${cls}" disabled title="Geçerli bir telefon numarası yok">Telefon yok</button>`;
  return `<a class="${cls}" href="${esc(waLink(c.whatsAppNumber, reminderText(c)))}" target="_blank" rel="noopener">Hatırlat</a>`;
}

function customerForm(c) {
  const owner = isOwner();
  openForm({
    title: c ? `Müşteri: ${c.name}` : 'Yeni müşteri',
    fields: [
      { name: 'name', label: 'Ad', value: c?.name || '', maxlength: 60, full: true, placeholder: 'ör. Ayşe Hanım' },
      { name: 'phone', label: 'Telefon', value: c?.phone || '', maxlength: 25, placeholder: '05xx xxx xx xx', hint: 'WhatsApp hatırlatması için' },
      owner ? { name: 'creditLimit', label: 'Borç sınırı (₺)', type: 'number', min: 0, step: '0.01', value: c?.creditLimit ?? '', hint: 'Boş: sınırsız' } : null,
      owner && !c ? { name: 'openingBalance', label: 'Devreden borç (₺)', type: 'number', step: '0.01', value: '', hint: 'Kâğıt defterdeki mevcut borcu' } : null,
      owner ? { name: 'note', label: 'Not', value: c?.note || '', maxlength: 200, full: true, placeholder: 'İsteğe bağlı' } : null,
      !owner ? { type: 'info', html: 'Borç sınırını ve devreden borcu dükkan sahibi girer.' } : null,
    ].filter(Boolean),
    onSubmit: async v => {
      if (!v.name) return 'Ad gerekli.';
      const res = await mutate(c ? 'PUT' : 'POST', c ? `/api/customers/${c.id}` : '/api/customers',
        { name: v.name, phone: v.phone, note: v.note || '', creditLimit: v.creditLimit ?? null, openingBalance: v.openingBalance ?? null });
      await loadCustomers();
      if (currentView === 'veresiye') render();
      if (currentView === 'satis' && !c && res?.data) { ui.posCustomerId = res.data.id; ui.posCustomer = v.name; refreshCart(); }
    },
  });
  // Sahip, düzenlerken müşteriyi silebilir (hareketi varsa arşivlenir; borcu varsa sunucu reddeder).
  if (c && owner) $('#modal-form .form-actions').insertAdjacentHTML('afterbegin',
    `<button type="button" class="btn danger-soft" data-action="delete-customer" data-id="${c.id}" style="margin-right:auto">Sil</button>`);
}

function paymentForm(c) {
  const owner = isOwner();
  openForm({
    title: `Tahsilat: ${c.name}`,
    fields: [
      c.balance != null ? { type: 'info', html: `Güncel borç: <b>${money(c.balance)}</b>` } : null,
      { name: 'amount', label: 'Alınan tutar (₺)', type: 'number', min: 0.01, step: '0.01', value: c.balance > 0 ? c.balance : '' },
      owner ? { name: 'date', label: 'Tarih', type: 'date', value: todayISO(), max: todayISO() } : null,
      { name: 'note', label: 'Not', value: '', maxlength: 120, full: true, placeholder: 'İsteğe bağlı' },
    ].filter(Boolean),
    submitText: 'Tahsil et',
    onSubmit: async v => {
      if (!(v.amount > 0)) return 'Tutar sıfırdan büyük olmalı.';
      await mutate('POST', `/api/customers/${c.id}/payments`, { amount: v.amount, date: v.date || null, note: v.note });
      if (currentView === 'veresiye') render();
    },
  });
}

function adjustForm(c) {
  openForm({
    title: `Düzeltme: ${c.name}`,
    fields: [
      { type: 'info', html: 'Borcu artırmak için artı, azaltmak için eksi tutar girin (ör. indirim için -50). Kasaya yazılmaz.' },
      { name: 'amount', label: 'Tutar (₺)', type: 'number', step: '0.01', value: '' },
      { name: 'date', label: 'Tarih', type: 'date', value: todayISO(), max: todayISO() },
      { name: 'note', label: 'Açıklama', value: '', maxlength: 120, full: true, placeholder: 'ör. Hesap kapatma indirimi' },
    ],
    onSubmit: async v => {
      if (!v.amount) return 'Tutar sıfır olamaz.';
      await mutate('POST', `/api/customers/${c.id}/adjustments`, { amount: v.amount, date: v.date || null, note: v.note });
      return () => showStatement(c.id);
    },
  });
}

function statementHTML(st) {
  const c = st.customer;
  return `<div class="statement">
    <h3>${esc(state.settings.shopName)} — ${esc(c.name)}</h3>
    <p class="muted">Hesap dökümü · ${fmtDate(todayISO())}${c.phone ? ` · ${esc(c.phone)}` : ''}</p>
    <div class="table-wrap"><table>
      <thead><tr><th>Tarih</th><th>İşlem</th><th>Açıklama</th><th class="r">Tutar</th><th class="r">Bakiye</th><th class="no-print"></th></tr></thead>
      <tbody>${st.from ? `<tr><td>${fmtDate(st.from)}</td><td colspan="3">Önceki devir</td><td class="r">${money(st.openingBalance)}</td><td class="no-print"></td></tr>` : ''}
      ${st.lines.map(l => `<tr>
        <td>${fmtDate(l.date)}</td><td>${ENTRY_TR[l.type] || l.type}</td>
        <td>${l.saleNo ? `<b>${esc(l.saleNo)}</b> ` : ''}${esc(l.note)}</td>
        <td class="r ${l.amount < 0 ? 'pos' : ''}">${l.amount < 0 ? '−' : '+'}${money(Math.abs(l.amount))}</td>
        <td class="r"><b>${money(l.balance)}</b></td>
        <td class="no-print">${isOwner() && l.type === 'Tahsilat' ? `<button class="icon-btn sm" data-action="cust-pay-delete" data-id="${l.id}" data-customer="${c.id}" title="Tahsilatı iptal et" aria-label="Tahsilatı iptal et">${ICON.trash}</button>` : ''}</td>
      </tr>`).join('') || `<tr><td colspan="6" class="muted">Hareket yok.</td></tr>`}</tbody>
      <tfoot><tr><td colspan="4"><b>Güncel bakiye</b></td><td class="r"><b>${money(st.closingBalance)}</b></td><td class="no-print"></td></tr></tfoot>
    </table></div></div>`;
}

function statementWhatsAppText(st) {
  const c = st.customer;
  const lines = st.lines.slice(-10).map(l => `${fmtDate(l.date)} ${ENTRY_TR[l.type] || l.type}${l.saleNo ? ' ' + l.saleNo : ''}: ${l.amount < 0 ? '−' : '+'}${money(Math.abs(l.amount))}`);
  return `Merhaba ${c.name}, ${state.settings.shopName} veresiye hesabınızın son hareketleri:\n${lines.join('\n')}\nGüncel bakiye: ${money(st.closingBalance)}. İyi günler dileriz.`;
}

async function showStatement(id) {
  try {
    const st = await api('GET', `/api/customers/${id}/statement`);
    ui.statement = st;
    const c = st.customer;
    const wa = c.whatsAppNumber ? `<a class="btn" href="${esc(waLink(c.whatsAppNumber, statementWhatsAppText(st)))}" target="_blank" rel="noopener">WhatsApp'la gönder</a>` : '';
    openPanel(`Döküm: ${c.name}`, `${statementHTML(st)}
      <div class="form-actions">${isOwner() ? `<button class="btn" data-action="cust-adjust" data-id="${c.id}">Düzeltme</button>` : ''}
        ${can(PERM.collect) ? `<button class="btn" data-action="cust-pay" data-id="${c.id}">Tahsilat</button>` : ''}
        ${wa}<button class="btn primary" data-action="print-statement">Yazdır</button></div>`, true);
  } catch (e) { if (e.status !== 401) toast(e.message, 'error'); }
}
