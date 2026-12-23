import { useState } from 'react'

const GATEWAY = import.meta.env.VITE_GATEWAY_URL
const USERS = [
  ['OrdersOnlyWriter', 'Orders-Only Writer (orders.access)'],
  ['FullAccessReader', 'Full Access Reader'],
  ['FullAccessWriter', 'Full Access Writer'],
]
const SERVICES = {
  orders: { label: 'Orders (PostgreSQL)', path: '/api/orders', body: { quantity: 1 } },
  inventory: { label: 'Inventory (Azure SQL)', path: '/api/inventory', body: { name: 'Mouse', stock: 10, price: 9.99 } },
}

export default function App() {
  const [labKey, setLabKey] = useState('')
  const [session, setSession] = useState(null)
  const [ids, setIds] = useState({ orders: '', inventory: '' })
  const [productId, setProductId] = useState('1')
  const [log, setLog] = useState([])

  const add = (line) => setLog((l) => [line, ...l].slice(0, 100))

  async function call(method, path, body, token = session?.token) {
    const isForm = body instanceof URLSearchParams
    try {
      const res = await fetch(GATEWAY + path, {
        method,
        headers: {
          'X-Correlation-ID': crypto.randomUUID(),
          // The browser sets Content-Type itself for form bodies.
          ...(body && !isForm && { 'Content-Type': 'application/json' }),
          ...(token && { Authorization: `Bearer ${token}` }),
        },
        body: isForm ? body : body && JSON.stringify(body),
      })
      const text = await res.text()
      let json = null
      try { json = text ? JSON.parse(text) : null } catch { /* non-JSON error body */ }
      const shown = json?.access_token ? `token issued, scope="${json.scope}"` : text.slice(0, 180)
      add(`${method} ${path} -> ${res.status} ${shown}`)
      return { status: res.status, json }
    } catch (e) {
      add(`${method} ${path} -> network/CORS error: ${e.message}`)
      return { status: 0 }
    }
  }

  async function login(username) {
    setSession(null)
    const form = new URLSearchParams({ grant_type: 'password', username, password: labKey })
    const r = await call('POST', '/connect/token', form, null)
    if (r.status === 200) setSession({ username, token: r.json.access_token, scope: r.json.scope })
  }

  const bodyFor = (key) =>
    key === 'orders' ? { productId: Number(productId), quantity: 1 } : SERVICES[key].body

  async function post(key) {
    const r = await call('POST', SERVICES[key].path, bodyFor(key))
    if (r.status === 201) {
      setIds((v) => ({ ...v, [key]: r.json.data.id }))
      if (key === 'inventory') setProductId(String(r.json.data.id))
    }
  }

  const burst = () => Promise.all(Array.from({ length: 30 }, () => call('GET', '/api/orders')))

  return (
    <main style={{ fontFamily: 'system-ui', maxWidth: 900, margin: '2rem auto', padding: '0 1rem' }}>
      <h1>OpsDemo</h1>
      <input type="password" placeholder="Lab key" value={labKey} onChange={(e) => setLabKey(e.target.value)} />{' '}
      {USERS.map(([name, label]) => (
        <button key={name} onClick={() => login(name)} style={{ marginRight: 4 }}>{label}</button>
      ))}
      <p>Signed in as: <b>{session ? `${session.username} [${session.scope}]` : 'nobody'}</b></p>
      <label>
        Product id to order:{' '}
        <input type="number" min="1" value={productId} onChange={(e) => setProductId(e.target.value)} />
      </label>
      {Object.entries(SERVICES).map(([key, s]) => (
        <section key={key}>
          <h3>{s.label}</h3>
          <button onClick={() => call('GET', s.path)}>GET</button>{' '}
          <button onClick={() => post(key)}>POST</button>{' '}
          <button disabled={!ids[key]} onClick={() => call('PUT', `${s.path}/${ids[key]}`, bodyFor(key))}>PUT</button>{' '}
          <button disabled={!ids[key]} onClick={() => call('DELETE', `${s.path}/${ids[key]}`)}>DELETE</button>
        </section>
      ))}
      <p><button onClick={burst}>Send 30 rapid requests (expect 429)</button></p>
      <pre style={{ whiteSpace: 'pre-wrap', fontSize: 13 }}>{log.join('\n')}</pre>
    </main>
  )
}
