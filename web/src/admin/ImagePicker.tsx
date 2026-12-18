import { ImagePlus } from 'lucide-react'
import { useId } from 'react'
import { uploadImage } from '../api'
import { Button, useAction } from '../ui'

export function ImagePicker({ label, value, onChange }: { label: string; value: string | null; onChange: (name: string | null) => void }) {
  const id = useId()
  const { busy, run } = useAction()
  const pick = (file: File | undefined) => {
    if (file) void run(async () => onChange(await uploadImage(file)))
  }
  return (
    <div className="field">
      <span className="label" id={`${id}-label`}>{label}</span>
      <div className="image-picker">
        {value ? <img src={`/media/${value}`} alt="" /> : <span className="image-empty"><ImagePlus aria-hidden /></span>}
        <div>
          <label className="button plain size-normal file-button" aria-busy={busy}>
            {busy ? 'Yükleniyor' : value ? 'Değiştir' : 'Görsel seç'}
            <input type="file" className="sr-only" accept="image/png,image/jpeg,image/webp" aria-labelledby={`${id}-label`} disabled={busy}
              onChange={(event) => {
                pick(event.target.files?.[0])
                event.target.value = ''
              }} />
          </label>
          {value && <Button variant="quiet" onClick={() => onChange(null)}>Kaldır</Button>}
        </div>
      </div>
    </div>
  )
}
