export function parseCsv(text) {
  const rows=[]; let row=[]; let field=''; let quoted=false
  for(let index=0;index<text.length;index++){
    const char=text[index]
    if(quoted){if(char==='"'&&text[index+1]==='"'){field+='"';index++}else if(char==='"')quoted=false;else field+=char}
    else if(char==='"')quoted=true
    else if(char===','){row.push(field);field=''}
    else if(char==='\n'){row.push(field);rows.push(row);row=[];field=''}
    else if(char!=='\r')field+=char
  }
  if(quoted)throw new Error('CSV có dấu ngoặc kép chưa đóng')
  if(field.length||row.length){row.push(field);rows.push(row)}
  const nonEmpty=rows.filter(line=>line.some(value=>value.trim()!==''))
  if(!nonEmpty.length)throw new Error('File CSV không có dữ liệu')
  const headers=nonEmpty.shift().map((value,index)=>(index===0?value.replace(/^\uFEFF/,''):value).trim())
  if(new Set(headers).size!==headers.length)throw new Error('CSV có tên cột trùng nhau')
  return {headers,rows:nonEmpty}
}

export function exportCsv(filename, rows) {
  const quote = value => {
    let text = String(value ?? '');
    if (typeof value === 'string' && /^(?:[\t\r\n]|\s*[=+@-])/.test(text)) text = `'${text}`;
    return `"${text.replaceAll('"', '""')}"`;
  }
  const csv='\uFEFF'+rows.map(row=>row.map(quote).join(',')).join('\r\n')
  const url=URL.createObjectURL(new Blob([csv],{type:'text/csv;charset=utf-8'}))
  const link=document.createElement('a');link.href=url;link.download=filename;link.click();URL.revokeObjectURL(url)
}
