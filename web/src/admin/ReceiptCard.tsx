import { useId } from 'react'
import type { Appearance, ReceiptText } from '../types'
import { Switch } from '../ui'

/** Hesap fişindeki işletmeye özel yazılar. Önizleme yazdıkça değişir. */
export function ReceiptCard({ appearance, value, onChange }: { appearance: Appearance; value: ReceiptText; onChange: (value: ReceiptText) => void }) {
  const change = (part: Partial<ReceiptText>) => onChange({ ...value, ...part })
  return (
    <section className="card form-card">
      <h2>Hesap fişi</h2>
      <div className="receipt-admin">
        <div>
          <TextArea label="Üst yazı" placeholder={'Adres\nTelefon'} value={value.header} onChange={(header) => change({ header })} />
          <TextArea label="Alt yazı" placeholder="Bizi tercih ettiğiniz için teşekkürler" value={value.footer} onChange={(footer) => change({ footer })} />
          <Switch label="Logoyu fişe bas" hint={appearance.logo ? undefined : 'Önce yukarıdan logo seçin.'} checked={value.showLogo} onChange={(showLogo) => change({ showLogo })} />
        </div>
        <div className="paper" aria-label="Fiş önizlemesi" role="img">
          {value.showLogo && appearance.logo && <img src={`/media/${appearance.logo}`} alt="" />}
          <strong>{appearance.name}</strong>
          <p>{value.header.trim()}</p>
          <hr />
          <div><span>2 x Çay</span><span>50</span></div>
          <div><b>TOPLAM</b><b>{appearance.currency}50</b></div>
          <hr />
          <p>{value.footer.trim()}</p>
          <small>Bilgi amaçlıdır, mali değeri yoktur.</small>
        </div>
      </div>
    </section>
  )
}

function TextArea({ label, value, placeholder, onChange }: { label: string; value: string; placeholder: string; onChange: (value: string) => void }) {
  const id = useId()
  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      <textarea id={id} rows={3} maxLength={200} value={value} placeholder={placeholder} onChange={(event) => onChange(event.target.value)} />
    </div>
  )
}
