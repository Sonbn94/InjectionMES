// Kịch bản: Quản trị sửa số đọc bộ đếm khuôn bị sai (chỉ chạy trên MES_THU cổng 8099) – 15/12/2026.
export default async function ({ go, ev, size, log, errors }) {
  await size(1366, 768, false);
  await go('#moldshot', 3000);

  const resJson = await ev(`(async function () {
    if (location.port !== '8099') throw new Error('Chỉ chạy trên MES_THU cổng 8099 (hiện tại: ' + location.port + ')');
    async function req(method, url, body) {
      var opt = { method: method, headers: { 'X-MES': '1' } };
      if (body !== undefined) {
        opt.headers['Content-Type'] = 'application/json';
        opt.body = JSON.stringify(body);
      }
      var r = await fetch(url, opt);
      var txt = await r.text();
      var json = null;
      try { json = txt ? JSON.parse(txt) : null; } catch (e) {}
      return { status: r.status, text: txt, json: json };
    }

    var listRes = await req('GET', '/api/moldshot');
    if (listRes.status !== 200 || !Array.isArray(listRes.json))
      return { ok: false, step: 1, err: 'GET /api/moldshot status=' + listRes.status };

    var molds = listRes.json.filter(function (x) { return x.LastValue !== null && x.LastValue !== undefined; });
    var target = null, moldId = null;
    for (var i = 0; i < molds.length; i++) {
      var hr = await req('GET', '/api/moldshot/' + molds[i].MoldId + '/history');
      if (hr.status !== 200 || !hr.json || !Array.isArray(hr.json.readings)) continue;
      var found = hr.json.readings.find(function (r) { return r.CounterValue !== null && r.CounterValue !== undefined; });
      if (found) { target = found; moldId = molds[i].MoldId; break; }
    }
    if (!target) return { ok: false, step: 1, err: 'Không tìm thấy dòng đọc bộ đếm có CounterValue.' };

    var V = Number(target.CounterValue);
    var url = '/api/moldshot/reading/' + target.Id + '/value';

    var s2 = await req('POST', url, { value: V, reason: 'thu' });
    var s3 = await req('POST', url, { value: V + 1, reason: '' });
    var s4 = await req('POST', url, { value: V + 1, reason: 'thu sua' });
    var h4 = await req('GET', '/api/moldshot/' + moldId + '/history');
    var r4 = (h4.json && h4.json.readings) ? h4.json.readings.find(function (r) { return r.Id === target.Id; }) : null;
    var s5 = await req('POST', url, { value: V, reason: 'tra lai' });

    var ok1 = s2.status === 400
      && s3.status === 400
      && s4.status === 200
      && !!r4 && Number(r4.CounterValue) === V + 1 && String(r4.Note || '').indexOf('Sửa số') >= 0
      && s5.status === 200;

    // Phần 2: xác nhận dòng về 0 với lý do "Lần đọc trước ghi nhầm" (không cần số đục, tự sửa dòng trước)
    var p2Log = [];
    var p2Res = { ok: false };
    var p2 = function (x) { return (x < 10 ? '0' : '') + x; };
    var now = new Date();
    var nowStr = now.getFullYear() + '-' + p2(now.getMonth() + 1) + '-' + p2(now.getDate()) + 'T' + p2(now.getHours()) + ':' + p2(now.getMinutes());
    var cand = listRes.json.filter(function (x) { return !x.NoCounter && x.LastValue !== null && x.LastValue !== undefined && Number(x.LastValue) > 100; });

    for (var j = 0; j < cand.length; j++) {
      var m2 = cand[j], mid2 = m2.MoldId;
      var hr2 = await req('GET', '/api/moldshot/' + mid2 + '/history');
      if (hr2.status !== 200 || !hr2.json || !Array.isArray(hr2.json.readings)) continue;
      var numReads = hr2.json.readings.filter(function (r) { return r.CounterValue !== null && r.CounterValue !== undefined; });
      if (!numReads.length) { p2Log.push('mold ' + mid2 + ': không có dòng CounterValue'); continue; }
      var prev2 = numReads[0];
      var V2 = Number(prev2.CounterValue);
      if (!(V2 > 100)) { p2Log.push('mold ' + mid2 + ': V=' + V2 + ' <= 100'); continue; }
      if (numReads.length > 1 && !prev2.IsReset && V2 - 20 < Number(numReads[1].CounterValue)) {
        p2Log.push('mold ' + mid2 + ': biên trước (' + numReads[1].CounterValue + ') > V-20 (' + (V2 - 20) + ')');
        continue;
      }

      var cv = document.createElement('canvas');
      cv.width = 64; cv.height = 64;
      var g2 = cv.getContext('2d');
      g2.fillStyle = '#222'; g2.fillRect(0, 0, 64, 64);
      g2.fillStyle = '#fff'; g2.font = '14px sans-serif'; g2.fillText(String(V2 - 10), 4, 36);
      var photo = cv.toDataURL('image/jpeg');

      var addRes = await req('POST', '/api/moldshot/reading', {
        moldId: mid2, kind: 'Check', value: V2 - 10, readAt: nowStr, reset: true, note: 'thu ghi nham', photo: photo
      });
      if (addRes.status !== 200 || !addRes.json || addRes.json.status !== 'Pending') {
        p2Log.push('mold ' + mid2 + ': POST reading status=' + addRes.status + ' body=' + addRes.text);
        continue;
      }

      var newId = null, c5 = null, delRes = null, newRow = null, prevAfter = null;
      try {
        var hrNew = await req('GET', '/api/moldshot/' + mid2 + '/history');
        if (hrNew.status === 200 && hrNew.json && Array.isArray(hrNew.json.readings)) {
          var foundNew = hrNew.json.readings.find(function (r) {
            return r.IsReset && Number(r.CounterValue) === V2 - 10 && String(r.Note || '').indexOf('thu ghi nham') >= 0;
          });
          if (foundNew) newId = foundNew.Id;
        }
        if (!newId) { p2Log.push('mold ' + mid2 + ': không tìm thấy newId sau khi ghi'); continue; }

        c5 = await req('POST', '/api/moldshot/confirm/' + newId, { reason: 'Lần đọc trước ghi nhầm' });

        var hrAfter = await req('GET', '/api/moldshot/' + mid2 + '/history');
        if (hrAfter.status === 200 && hrAfter.json && Array.isArray(hrAfter.json.readings)) {
          newRow = hrAfter.json.readings.find(function (r) { return r.Id === newId; });
          prevAfter = hrAfter.json.readings.find(function (r) { return r.Id === prev2.Id; });
        }

        var ok2 = c5.status === 200
          && !!newRow && newRow.IsReset === false && newRow.Status === 'Confirmed'
          && !!prevAfter && prevAfter.CounterValue === null && String(prevAfter.Note || '').indexOf('Số sai') >= 0;

        p2Res = {
          ok: ok2, moldId: mid2, prevId: prev2.Id, newId: newId, V: V2,
          confirm: c5.status,
          newAfter: newRow ? { IsReset: newRow.IsReset, Status: newRow.Status } : null,
          prevAfterValue: prevAfter ? prevAfter.CounterValue : null,
          prevAfterNote: prevAfter ? prevAfter.Note : null,
          restoreSql: c5.status === 200 ? { id: prev2.Id, value: V2 } : null
        };
      } finally {
        if (newId) delRes = await req('DELETE', '/api/moldshot/reading/' + newId);
        p2Res.cleanupDelete = delRes ? delRes.status : null;
        if (delRes && delRes.status !== 200) p2Res.ok = false;
      }
      break;
    }

    var ok = ok1 && p2Res.ok;

    return {
      ok: ok,
      part1: {
        ok: ok1,
        moldId: moldId,
        readingId: target.Id,
        oldValue: V,
        step2: s2.status,
        step3: s3.status,
        step4: s4.status,
        after4Value: r4 ? r4.CounterValue : null,
        after4Note: r4 ? r4.Note : null,
        step5: s5.status
      },
      part2: p2Res,
      part2Skipped: p2Log
    };
  })()`);

  log('sua_so_dem_khuon', resJson);
  log('loi JS', JSON.stringify(errors()));

  const parsed = typeof resJson === 'string' ? JSON.parse(resJson) : resJson;
  if (!parsed.ok) throw new Error('Kiểm thử sửa số đếm khuôn thất bại: ' + resJson);
}
