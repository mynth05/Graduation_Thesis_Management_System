import { api, bind, box, date, downloads, empty, esc, icon, line, notify, state as s } from './ui.js';
// UC09: giảng viên hướng dẫn xem báo cáo cuối rồi xác nhận hoặc từ chối cho bảo vệ.
export async function defense() {
    if (!s.round) return { html: box('', empty('Chưa có đợt đồ án.')) };
    const list = await api(s.base + '/defense/waiting');
    const theses = await Promise.all(list.map(x => api('theses/' + x.thesisId)));
    const card = (x, i) => {
        const file = theses[i].finalReports.find(r => r.version === x.reportVersion);
        return box(x.studentName + ' · ' + x.studentCode,
            line('Đề tài', `<b>${esc(x.title)}</b>`) + line('Đã nộp', `${date(x.submittedAt)} · Phiên bản ${x.reportVersion}`) +
            (file ? `<button class="btn btn-link px-0 text-break" data-download="theses/${x.thesisId}/submissions/${file.id}/file">${icon('download')} ${esc(file.fileName)}</button>` : '') +
            `<form id="defense-${x.thesisId}" class="item"><label>Lý do nếu từ chối<textarea name="reason" maxlength="1000" class="form-control"></textarea></label>
   <button class="btn btn-primary" value="approve">Đủ điều kiện bảo vệ</button> <button class="btn btn-outline-danger" value="reject">Từ chối</button></form>`);
    };
    return {
        html: `<div class="stack">${list.map(card).join('') || box('', empty('Không có đồ án chờ xác nhận.'))}</div>`,
        mount() {
            downloads();
            for (const x of list) bind('#defense-' + x.thesisId, async (data, b) => {
                const reject = b.value === 'reject', reason = data.get('reason').trim();
                if (reject && !reason) throw Error('Vui lòng nhập lý do từ chối.');
                if (!confirm(reject ? 'Từ chối cho đồ án này bảo vệ? Đồ án sẽ dừng và tính 0 điểm.' : 'Xác nhận đồ án đủ điều kiện bảo vệ? Sinh viên sẽ không nộp lại được báo cáo cuối.')) return;
                await api('theses/' + x.thesisId + '/defense/' + b.value, 'POST', reject ? { reason, reportVersion: x.reportVersion } : { reportVersion: x.reportVersion });
                notify(reject ? 'Đã từ chối và báo cho sinh viên.' : 'Đã xác nhận đủ điều kiện bảo vệ.'); await s.render();
            });
        }
    };
}