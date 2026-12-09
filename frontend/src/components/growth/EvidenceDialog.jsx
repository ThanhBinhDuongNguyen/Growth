import { useEffect, useId, useRef, useState } from 'react'
import { X } from 'lucide-react'
import { trapDialogFocus } from '../../lib/dialog-focus'

export default function EvidenceDialog({ title, sources, onClose, children }) {
  const dialog = useRef(null)
  const headingId = useId()
  const searchId = useId()
  const [search, setSearch] = useState('')
  const visibleSources = sources.filter(source => source.toLocaleLowerCase('vi').includes(search.trim().toLocaleLowerCase('vi')))

  useEffect(() => {
    const element = dialog.current
    const trigger = document.activeElement
    element.showModal()
    return () => {
      element.close()
      if (trigger instanceof HTMLElement && trigger.isConnected) trigger.focus()
    }
  }, [])

  return <dialog ref={dialog} className="growth-evidence-dialog" aria-labelledby={headingId}
    onKeyDown={trapDialogFocus}
    onCancel={event => { event.preventDefault(); event.stopPropagation(); onClose() }}
    onClick={event => { if (event.target === dialog.current) onClose() }}>
    <header className="growth-evidence-heading">
      <h2 id={headingId}>{title}</h2>
      <button type="button" className="icon-button" aria-label="Đóng popup bằng chứng" onClick={onClose}><X size={20}/></button>
    </header>
    <div className="growth-evidence-body">
      {children}
      <div className="growth-evidence-search">
        <label htmlFor={searchId}>Tìm mã nguồn hoặc bằng chứng</label>
        <input id={searchId} type="search" value={search} onChange={event => setSearch(event.target.value)} placeholder="Nhập mã nguồn, mã đơn hoặc tên file…"/>
        <span role="status">{visibleSources.length} / {sources.length} nguồn</span>
      </div>
      {visibleSources.length ? <ul className="growth-evidence-sources">{visibleSources.map((source, index) => <li key={index}><code>{source}</code></li>)}</ul>
        : <p className="growth-evidence-empty">{sources.length ? 'Không tìm thấy nguồn phù hợp.' : 'Chưa có bằng chứng cho bản ghi này.'}</p>}
    </div>
    <footer className="growth-evidence-footer"><button type="button" className="button" onClick={onClose}>Đóng</button></footer>
  </dialog>
}
