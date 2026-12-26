import { useMemo, useRef, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowLeft, Pencil, Plus, RotateCcw, Send, Trash2 } from 'lucide-react'
import { useAuthStore } from '../../../store/authStore'
import { api, formatTime, seconds, send, timeAgo, type ChatMessage, type ChatSession, type Fact, type Status } from '../api'
import { Badge, Bilingual, Button, Empty, ErrorBox, IconButton, LangHeading, PageHeader, Panel, Skeleton, Tabs, TextArea, TextInput, useConfirm, useToast } from '../ui'

type Tab = 'chats' | 'stats' | 'facts' | 'try'

// Safe inline markdown renderer for Admin transcript & Try tab (**bold** and `code`).
function RichText({ text }: { text: string }) {
  const parts = text.split(/(\*\*[^*\n]+\*\*|`[^`\n]+`)/g)
  return (
    <>
      {parts.map((part, i) => {
        if (part.startsWith('**') && part.endsWith('**') && part.length > 4) {
          return <strong key={i}>{part.slice(2, -2)}</strong>
        }
        if (part.startsWith('`') && part.endsWith('`') && part.length > 2) {
          return <code key={i} className="rounded bg-surface px-1 py-0.5 font-mono text-[0.85em]">{part.slice(1, -1)}</code>
        }
        return <span key={i}>{part}</span>
      })}
    </>
  )
}

// ─── Extra Live Facts (chicken_*) ───────────────────────

type FactDraft = Omit<Fact, 'id'>
const EMPTY_FACT: FactDraft = { key: 'chicken_', label: '', valueVi: '', valueEn: '', order: 100, enabled: true }

function ChickenFactForm({ fact, onClose }: { fact: Fact | null; onClose: () => void }) {
  const qc = useQueryClient()
  const toast = useToast()
  const [d, setD] = useState<FactDraft>(
    fact
      ? { key: fact.key, label: fact.label, valueVi: fact.valueVi, valueEn: fact.valueEn, order: fact.order, enabled: fact.enabled }
      : EMPTY_FACT,
  )
  const save = useMutation({
    mutationFn: () => {
      const cleanKey = d.key.startsWith('chicken_') ? d.key : `chicken_${d.key}`
      const payload = { ...d, key: cleanKey }
      return fact ? send(`ai/facts/${fact.id}`, 'PUT', payload) : send('ai/facts', 'POST', payload)
    },
    onSuccess: () => {
      toast.ok('Đã lưu. Chicken Friend dùng ngay ở câu hỏi tiếp theo.')
      qc.invalidateQueries({ queryKey: ['facts', 'chicken'] })
      onClose()
    },
    onError: (e: Error) => toast.error(e.message),
  })
  return (
    <Panel title={fact ? `Sửa: ${fact.label}` : 'Thông tin bổ sung mới'}>
      <div className="space-y-4">
        <div className="grid gap-4 md:grid-cols-2">
          <TextInput label="Tên mục" value={d.label} onChange={(v) => setD({ ...d, label: v })} max={60} placeholder="Ví dụ: Bảo trì" />
          <TextInput
            label="Mã (tự thêm tiền tố chicken_)"
            value={d.key}
            onChange={(v) => setD({ ...d, key: v.replace(/[^a-zA-Z0-9_-]/g, '') })}
            max={40}
            placeholder="chicken_maintenance"
          />
        </div>
        <LangHeading />
        <Bilingual
          vi={<TextArea label="Nội dung" value={d.valueVi} onChange={(v) => setD({ ...d, valueVi: v })} rows={3} lang="vi" />}
          en={<TextArea label="Content (EN)" value={d.valueEn} onChange={(v) => setD({ ...d, valueEn: v })} rows={3} lang="en" />}
        />
        <label className="flex items-center gap-2 font-body text-sm text-text-main">
          <input type="checkbox" checked={d.enabled} onChange={(e) => setD({ ...d, enabled: e.target.checked })} className="h-4 w-4 accent-primary" />
          Đang dùng
        </label>
        <div className="flex gap-2">
          <Button onClick={() => save.mutate()} loading={save.isPending} disabled={!d.key || !d.label || !d.valueVi}>Lưu</Button>
          <Button variant="secondary" onClick={onClose}>Huỷ</Button>
        </div>
      </div>
    </Panel>
  )
}

function ChickenFacts() {
  const qc = useQueryClient()
  const toast = useToast()
  const confirm = useConfirm()
  const [editing, setEditing] = useState<Fact | 'new' | null>(null)
  const { data, isLoading, error, refetch } = useQuery({ queryKey: ['facts', 'chicken'], queryFn: () => api<Fact[]>('ai/facts?bot=chicken') })

  const toggle = useMutation({
    mutationFn: (f: Fact) => send(`ai/facts/${f.id}`, 'PUT', { key: f.key, label: f.label, valueVi: f.valueVi, valueEn: f.valueEn, order: f.order, enabled: f.enabled }),
    onError: (e: Error) => toast.error(e.message),
    onSettled: () => qc.invalidateQueries({ queryKey: ['facts', 'chicken'] }),
  })
  const remove = useMutation({
    mutationFn: (id: string) => send(`ai/facts/${id}`, 'DELETE'),
    onSuccess: () => {
      toast.ok('Đã xoá.')
      qc.invalidateQueries({ queryKey: ['facts', 'chicken'] })
    },
    onError: (e: Error) => toast.error(e.message),
  })

  if (editing) return <ChickenFactForm fact={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />
  if (isLoading) return <Skeleton rows={3} />
  if (error) return <ErrorBox error={error} retry={() => refetch()} />
  const facts = data ?? []

  return (
    <>
      <div className="mb-4 flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
        <p className="max-w-2xl font-body text-sm text-text-muted">
          Bộ hướng dẫn chuẩn của ChickenNote đã nạp sẵn trong <code>src/Portfolio.AI/bots/chicken/knowledge.md</code>. Các mục ở đây dùng để bổ sung thông báo nóng (ví dụ mẹo mới, lưu ý bảo trì) mà không cần deploy lại.
        </p>
        <Button icon={<Plus size={14} />} onClick={() => setEditing('new')}>Thêm</Button>
      </div>
      {facts.length === 0 ? (
        <Empty title="Chưa có thông tin bổ sung nào" />
      ) : (
        <div className="divide-y divide-border border border-border">
          {facts.map((f) => (
            <div key={f.id} className={`flex items-start gap-3 px-4 py-3 ${f.enabled ? '' : 'opacity-50'}`}>
              <div className="min-w-0 flex-1">
                <p className="flex flex-wrap items-center gap-2 font-body text-sm font-semibold text-text-main">
                  {f.label}
                  <code className="font-mono text-[11px] text-text-muted">{f.key}</code>
                  {!f.enabled && <Badge>Tạm tắt</Badge>}
                </p>
                <p className="mt-0.5 font-body text-sm text-text-muted">{f.valueVi}</p>
              </div>
              <input
                type="checkbox"
                checked={f.enabled}
                aria-label={`Dùng ${f.label}`}
                onChange={(e) => toggle.mutate({ ...f, enabled: e.target.checked })}
                className="mt-1 h-4 w-4 accent-primary"
              />
              <IconButton label="Sửa" onClick={() => setEditing(f)}><Pencil size={14} /></IconButton>
              <IconButton
                label="Xoá"
                className="hover:border-red-500 hover:text-red-400"
                onClick={async () => {
                  if (await confirm({ title: `Xoá "${f.label}"?`, text: 'Chicken Friend sẽ bỏ thông tin bổ sung này.', action: 'Xoá', danger: true })) remove.mutate(f.id)
                }}
              >
                <Trash2 size={14} />
              </IconButton>
            </div>
          ))}
        </div>
      )}
    </>
  )
}

// ─── Conversations by Workspace #code ───────────────────

function Transcript({ session, onBack }: { session: ChatSession; onBack: () => void }) {
  const qc = useQueryClient()
  const toast = useToast()
  const confirm = useConfirm()
  const { data, isLoading, error } = useQuery({ queryKey: ['chat', session.sessionId], queryFn: () => api<ChatMessage[]>(`ai/sessions/${session.sessionId}/messages`) })
  const remove = useMutation({
    mutationFn: () => send(`ai/sessions/${session.sessionId}`, 'DELETE'),
    onSuccess: () => {
      toast.ok('Đã xoá hội thoại.')
      qc.invalidateQueries({ queryKey: ['chat-sessions', 'chicken'] })
      onBack()
    },
    onError: (e: Error) => toast.error(e.message),
  })

  return (
    <div className="border border-border bg-surface">
      <div className="flex flex-wrap items-center justify-between gap-2 border-b border-border px-4 py-3">
        <button type="button" onClick={onBack} className="inline-flex items-center gap-2 font-mono text-xs font-bold uppercase tracking-widest text-text-muted hover:text-primary lg:hidden">
          <ArrowLeft size={14} /> Danh sách
        </button>
        <div className="flex min-w-0 items-center gap-2">
          {session.workspaceCode && <Badge>#{session.workspaceCode}</Badge>}
          <span className="truncate font-mono text-xs text-text-muted">#{session.sessionId.slice(0, 12)}</span>
          {session.isTest && <Badge>Thử</Badge>}
        </div>
        <Button
          variant="danger"
          className="h-8 px-3"
          icon={<Trash2 size={13} />}
          loading={remove.isPending}
          onClick={async () => {
            if (await confirm({ title: 'Xoá hội thoại này?', text: 'Không khôi phục được.', action: 'Xoá', danger: true })) remove.mutate()
          }}
        >
          Xoá
        </Button>
      </div>
      <div className="admin-scroll max-h-[65vh] space-y-3 overflow-y-auto p-4">
        {isLoading && <Skeleton rows={2} />}
        {error && <ErrorBox error={error} />}
        {data?.map((m) => (
          <div key={m.id} className={`flex ${m.role === 'user' ? 'justify-end' : 'justify-start'}`}>
            <div className={`max-w-[85%] px-3.5 py-2.5 ${m.role === 'user' ? 'bg-primary text-black' : 'border border-border bg-obsidian text-text-main'}`}>
              <p className="whitespace-pre-wrap break-words font-body text-sm leading-relaxed">
                {m.role === 'assistant' ? <RichText text={m.content} /> : m.content}
              </p>
              <p className={`mt-1 font-mono text-[10px] ${m.role === 'user' ? 'text-black/60' : 'text-text-muted'}`}>
                {formatTime(m.createdAt)}
                {m.role === 'assistant' && m.totalMs != null && ` · chữ đầu ${seconds(m.firstTokenMs)}, xong ${seconds(m.totalMs)}`}
              </p>
            </div>
          </div>
        ))}
      </div>
    </div>
  )
}

function ChickenChats() {
  const [params, setParams] = useSearchParams()
  const [showTests, setShowTests] = useState(false)
  const [codeFilter, setCodeFilter] = useState('')
  const { data, isLoading, error, refetch } = useQuery({ queryKey: ['chat-sessions', 'chicken'], queryFn: () => api<ChatSession[]>('ai/sessions?bot=chicken') })
  const selectedId = params.get('session')
  const open = (id: string | null) => setParams(id ? { tab: 'chats', session: id } : { tab: 'chats' })

  if (isLoading) return <Skeleton rows={4} />
  if (error) return <ErrorBox error={error} retry={() => refetch()} />

  const needle = codeFilter.trim().toLowerCase()
  const sessions = (data ?? []).filter((s) => {
    if (!showTests && s.isTest) return false
    if (needle && !(s.workspaceCode ?? '').toLowerCase().includes(needle) && !s.sessionId.toLowerCase().includes(needle)) return false
    return true
  })
  const selected = (data ?? []).find((s) => s.sessionId === selectedId) ?? null

  return (
    <div className="grid gap-4 lg:grid-cols-[minmax(0,2fr)_minmax(0,3fr)]">
      <div className={selected ? 'hidden lg:block' : ''}>
        <div className="mb-3 space-y-2">
          <input
            value={codeFilter}
            onChange={(e) => setCodeFilter(e.target.value)}
            placeholder="Lọc theo mã note (vd: test123)…"
            aria-label="Lọc theo mã note"
            className="w-full border border-border bg-obsidian px-3 py-2 font-mono text-xs text-text-main focus:border-primary focus:outline-none"
          />
          <div className="flex items-center justify-between">
            <p className="font-body text-sm text-text-muted">{sessions.length} phiên · giữ 90 ngày</p>
            <label className="flex items-center gap-2 font-body text-xs text-text-muted">
              <input type="checkbox" checked={showTests} onChange={(e) => setShowTests(e.target.checked)} className="accent-primary" />
              Hiện phiên hỏi thử
            </label>
          </div>
        </div>
        {sessions.length === 0 ? (
          <Empty title="Chưa có hội thoại nào" />
        ) : (
          <ul className="admin-scroll max-h-[70vh] divide-y divide-border overflow-y-auto border border-border">
            {sessions.map((s) => (
              <li key={s.sessionId}>
                <button
                  type="button"
                  onClick={() => open(s.sessionId)}
                  className={`flex w-full items-center justify-between gap-3 px-4 py-3 text-left hover:bg-surface ${selectedId === s.sessionId ? 'bg-surface' : ''}`}
                >
                  <span className="flex min-w-0 items-center gap-2">
                    <span className="truncate font-mono text-xs font-bold text-primary">{s.workspaceCode ? `#${s.workspaceCode}` : `#${s.sessionId.slice(0, 8)}`}</span>
                    {s.messageCount != null && <span className="font-mono text-[10px] text-text-muted">{s.messageCount} tin</span>}
                    {s.isTest && <Badge>Thử</Badge>}
                  </span>
                  <span className="shrink-0 font-mono text-[11px] text-text-muted">{timeAgo(s.lastMessageAt)}</span>
                </button>
              </li>
            ))}
          </ul>
        )}
      </div>
      <div className={selected ? '' : 'hidden lg:block'}>
        {selected ? (
          <Transcript key={selected.sessionId} session={selected} onBack={() => open(null)} />
        ) : (
          <div className="flex min-h-48 items-center justify-center border border-dashed border-border font-body text-sm text-text-muted">Chọn một phiên để xem mã note đó đã hỏi gì.</div>
        )}
      </div>
    </div>
  )
}

// ─── Numbers ────────────────────────────────────────────

function ChickenStats() {
  const { data, isLoading, error, refetch } = useQuery({ queryKey: ['status'], queryFn: () => api<Status>('admin/status') })
  if (isLoading) return <Skeleton rows={3} />
  if (error || !data) return <ErrorBox error={error} retry={() => refetch()} />
  const c = data.chickenChat ?? { sessions7d: 0, replies7d: 0, medianFirstTokenMs: null, medianReplyMs: null, refused7d: 0, days: [] }
  return (
    <>
      <div className="mb-6 grid grid-cols-2 gap-3 lg:grid-cols-4">
        {[
          ['Phiên 7 ngày', c.sessions7d],
          ['Câu trả lời', c.replies7d],
          ['Chữ đầu (trung vị)', seconds(c.medianFirstTokenMs)],
          ['Trọn câu (trung vị)', seconds(c.medianReplyMs)],
        ].map(([label, value]) => (
          <div key={label as string} className="border border-border bg-surface p-4">
            <p className="font-mono text-[11px] font-bold uppercase tracking-widest text-text-muted">{label}</p>
            <p className="mt-2 font-heading text-3xl font-bold text-text-main">{value}</p>
          </div>
        ))}
      </div>
      <Panel title="Theo ngày (giờ Việt Nam, không tính phiên hỏi thử)">
        <table className="w-full font-body text-sm">
          <thead>
            <tr className="border-b border-border text-left font-mono text-[11px] uppercase tracking-widest text-text-muted">
              <th className="py-2 font-bold">Ngày</th>
              <th className="py-2 text-right font-bold">Câu trả lời</th>
              <th className="py-2 text-right font-bold">Trọn câu (trung vị)</th>
            </tr>
          </thead>
          <tbody>
            {[...c.days].reverse().map((d) => (
              <tr key={d.date} className="border-b border-border last:border-0">
                <td className="py-2 text-text-main">{d.date.slice(8)}/{d.date.slice(5, 7)}</td>
                <td className="py-2 text-right text-text-main">{d.replies}</td>
                <td className="py-2 text-right text-text-muted">{seconds(d.medianMs)}</td>
              </tr>
            ))}
          </tbody>
        </table>
        <p className="mt-4 font-body text-xs text-text-muted">
          Dùng chung model {data.ollama.model}{data.ollama.gpuPercent != null ? ` (${data.ollama.gpuPercent}% trên GPU)` : ''} và hàng chờ với Sigma Cat.
        </p>
      </Panel>
    </>
  )
}

// ─── Test Chicken Friend (all 6 languages) ──────────────

const newTestSession = () => `chktest-${Math.random().toString(36).slice(2, 12)}`

function ChickenTry() {
  const qc = useQueryClient()
  const token = useAuthStore((s) => s.token)
  const [session, setSession] = useState(newTestSession)
  const [lang, setLang] = useState<'en' | 'vi' | 'es' | 'pt' | 'ja' | 'hi'>('vi')
  const [code, setCode] = useState('test123')
  const [input, setInput] = useState('')
  const [messages, setMessages] = useState<{ role: 'user' | 'assistant' | 'notice'; text: string; ms?: number }[]>([])
  const [busy, setBusy] = useState(false)
  const listRef = useRef<HTMLDivElement>(null)
  const scroll = () => requestAnimationFrame(() => listRef.current?.scrollTo({ top: listRef.current.scrollHeight }))

  const ask = async () => {
    const question = input.trim()
    if (!question || busy) return
    setInput('')
    setBusy(true)
    setMessages((m) => [...m, { role: 'user', text: question }, { role: 'assistant', text: '' }])
    scroll()
    const started = performance.now()
    try {
      const res = await fetch('/api/ai/chat/stream', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${token}`, 'X-Admin-Test': '1' },
        body: JSON.stringify({ sessionId: session, message: question, lang, bot: 'chicken', workspaceCode: code.trim() || 'demo' }),
      })
      const reader = res.body!.getReader()
      const decoder = new TextDecoder()
      let buffer = ''
      for (;;) {
        const { done, value } = await reader.read()
        if (done) break
        buffer += decoder.decode(value, { stream: true })
        const events = buffer.split('\n\n')
        buffer = events.pop() ?? ''
        for (const event of events) {
          const data = event.replace(/^data: /, '').trim()
          if (!data || data === '[DONE]') continue
          const parsed = JSON.parse(data)
          setMessages((m) => {
            const next = [...m]
            const last = next[next.length - 1]
            if (parsed.token) next[next.length - 1] = { ...last, text: last.text + parsed.token }
            if (parsed.notice) next[next.length - 1] = { role: 'notice', text: parsed.notice }
            return next
          })
          scroll()
        }
      }
      const ms = Math.round(performance.now() - started)
      setMessages((m) => m.map((x, i) => (i === m.length - 1 && x.role === 'assistant' ? { ...x, ms } : x)))
    } catch {
      setMessages((m) => [...m.slice(0, -1), { role: 'notice', text: 'Không gọi được Chicken Friend. Model có thể đang khởi động.' }])
    } finally {
      setBusy(false)
      qc.invalidateQueries({ queryKey: ['chat-sessions', 'chicken'] })
    }
  }

  return (
    <div className="border border-border bg-surface">
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border px-4 py-3">
        <p className="font-body text-sm text-text-muted">Hỏi thử như người dùng ChickenNote. Không gửi Telegram, không tính vào số liệu.</p>
        <div className="flex flex-wrap items-center gap-2">
          <input
            value={code}
            onChange={(e) => setCode(e.target.value)}
            placeholder="Mã note"
            aria-label="Mã note thử"
            className="h-9 w-28 border border-border bg-obsidian px-2 font-mono text-xs text-text-main"
          />
          <select value={lang} onChange={(e) => setLang(e.target.value as typeof lang)} aria-label="Ngôn ngữ" className="h-9 border border-border bg-obsidian px-2 font-mono text-xs text-text-main">
            <option value="vi">VI</option>
            <option value="en">EN</option>
            <option value="es">ES</option>
            <option value="pt">PT</option>
            <option value="ja">JA</option>
            <option value="hi">HI</option>
          </select>
          <Button variant="secondary" className="h-9" icon={<RotateCcw size={13} />} onClick={() => { setSession(newTestSession()); setMessages([]) }}>
            Phiên mới
          </Button>
        </div>
      </div>
      <div ref={listRef} className="admin-scroll h-[50vh] min-h-72 space-y-3 overflow-y-auto p-4">
        {messages.length === 0 && <p className="pt-10 text-center font-body text-sm text-text-muted">Thử hỏi: “Tô đậm trên điện thoại bấm sao?” hoặc “How do I export PDF?”</p>}
        {messages.map((m, i) => (
          <div key={i} className={`flex ${m.role === 'user' ? 'justify-end' : 'justify-start'}`}>
            <div
              className={`max-w-[85%] px-3.5 py-2.5 font-body text-sm leading-relaxed ${
                m.role === 'user' ? 'bg-primary text-black' : m.role === 'notice' ? 'border border-amber-500/50 text-amber-300' : 'border border-border bg-obsidian text-text-main'
              }`}
            >
              <p className="whitespace-pre-wrap break-words">
                {m.role === 'assistant' && m.text ? <RichText text={m.text} /> : m.text || (busy && i === messages.length - 1 ? '…' : '')}
              </p>
              {m.ms != null && <p className="mt-1 font-mono text-[10px] text-text-muted">{seconds(m.ms)}</p>}
            </div>
          </div>
        ))}
      </div>
      <form
        className="flex gap-2 border-t border-border p-3"
        onSubmit={(e) => {
          e.preventDefault()
          ask()
        }}
      >
        <input
          value={input}
          maxLength={600}
          onChange={(e) => setInput(e.target.value)}
          placeholder="Hỏi Chicken Friend…"
          aria-label="Câu hỏi thử"
          className="min-w-0 flex-1 border border-border bg-obsidian px-3.5 py-2.5 font-body text-sm text-text-main focus:border-primary focus:outline-none"
        />
        <Button type="submit" loading={busy} disabled={!input.trim()} icon={<Send size={14} />}>Hỏi</Button>
      </form>
    </div>
  )
}

export function ChickenFriend() {
  const [params, setParams] = useSearchParams()
  const tab = (params.get('tab') as Tab) || 'chats'
  const tabs = useMemo(
    () => [
      { value: 'chats' as Tab, label: 'Hội thoại' },
      { value: 'stats' as Tab, label: 'Số liệu' },
      { value: 'facts' as Tab, label: 'Kiến thức bổ sung' },
      { value: 'try' as Tab, label: 'Hỏi thử' },
    ],
    [],
  )
  return (
    <>
      <PageHeader title="Chicken Friend" description="Trợ lý hướng dẫn tính năng trên ChickenNote (note.dangvykhoi.com). Dùng chung model Ollama với Sigma Cat." />
      <Tabs value={tab} onChange={(t) => setParams({ tab: t })} tabs={tabs} />
      {tab === 'chats' && <ChickenChats />}
      {tab === 'stats' && <ChickenStats />}
      {tab === 'facts' && <ChickenFacts />}
      {tab === 'try' && <ChickenTry />}
    </>
  )
}
