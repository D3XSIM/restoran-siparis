export type Role = 'till' | 'waiter' | 'kitchen'
export type ItemStatus = 'waiting' | 'preparing' | 'ready' | 'served' | 'cancelled'
export type PaymentMethod = 'cash' | 'card'

/** Tutarlar kuruş, zamanlar Unix milisaniyedir. */
export type Appearance = {
  setupDone: boolean
  name: string
  theme: 'light' | 'dark'
  accentColor: string
  backgroundColor: string | null
  backgroundImage: string | null
  logo: string | null
  fontScale: number
  currency: string
  tableColor: string | null
  corners: 'square' | 'normal' | 'round'
}

export type ReceiptText = { header: string; footer: string; showLogo: boolean }

/** price: ürün fiyatına eklenen fark, eksi olabilir. */
export type OptionGroup = { name: string; isMultiple: boolean; options: { name: string; price: number }[] }
export type ChosenOption = { group: string; name: string }

export type Product = {
  id: number
  categoryId: number
  name: string
  description: string
  price: number
  image: string | null
  isAvailable: boolean
  trackStock: boolean
  stock: number
  lowStockThreshold: number
  optionGroups: OptionGroup[]
}
export type Category = { id: number; name: string; sendToKitchen: boolean; products: Product[] }

/** Müşterinin QR kodla gördüğü menü. */
export type PublicCategory = {
  name: string
  products: { name: string; description: string; price: number; image: string | null; isSoldOut: boolean; optionGroups: OptionGroup[] }[]
}

export type TableOrder = {
  id: number
  openedAt: number
  total: number
  remaining: number
  itemCount: number
  readyCount: number
}
export type Table = { id: number; name: string; order: TableOrder | null }
export type Takeaway = { id: number; name: string; order: TableOrder }
export type Section = { id: number; name: string; tables: Table[] }

/** hasArrived: saatine yakın masaya hesap açılmış, misafir oturmuş sayılır. */
export type Reservation = { id: number; tableId: number; tableName: string; at: number; name: string; note: string; hasArrived: boolean }

export type OrderItem = {
  id: number
  productId: number
  productName: string
  /** Seçilenlerin adları, yoksa boş. */
  options: string
  unitPrice: number
  quantity: number
  note: string
  status: ItemStatus
  forKitchen: boolean
  createdBy: string
  createdAt: number
  cancelReason: string | null
  cancelledBy: string | null
}
export type Payment = { id: string; method: PaymentMethod; amount: number; createdAt: number }
/** Adres boşsa müşteri siparişi gelip alır. */
export type Customer = { name: string; phone: string; address: string }
export type Order = {
  id: number
  /** Paket siparişinde null. */
  tableId: number | null
  tableName: string
  customer: Customer | null
  isOpen: boolean
  openedAt: number
  discountPercent: number
  discountAmount: number
  subtotal: number
  discount: number
  total: number
  paid: number
  remaining: number
  items: OrderItem[]
  payments: Payment[]
}

export type KitchenItem = { id: number; productName: string; options: string; quantity: number; note: string; status: ItemStatus; statusChangedAt: number }
export type KitchenTicket = { id: string; tableName: string; createdBy: string; createdAt: number; items: KitchenItem[] }

export type Period = 'day' | 'week' | 'month'
export type Sales = { name: string; quantity: number; amount: number }
/** Günler "2026-12-19" biçimindedir; to dönemin son günüdür. */
export type Report = {
  period: Period
  from: string
  to: string
  today: string
  cash: number
  card: number
  orderCount: number
  discount: number
  voided: number
  openCount: number
  openAmount: number
  /** Tek günlük raporda boştur. */
  days: { date: string; cash: number; card: number; orderCount: number }[]
  products: Sales[]
  waiters: Sales[]
  cancelled: {
    id: number
    tableName: string
    productName: string
    quantity: number
    amount: number
    reason: string
    cancelledBy: string
    cancelledAt: number
  }[]
}

export type Device = { id: number; name: string; role: Role; isLocal: boolean; createdAt: number; lastSeenAt: number }
export type Backup = { name: string; size: number; createdAt: number }
/** current: yedek belleği takılıysa yeri, değilse null. */
export type ExternalBackup = { drives: { root: string; name: string }[]; isOn: boolean; current: string | null; copiedAt: number | null }
/** latest: yalnızca kurulu olandan yeni bir sürüm varsa dolu. */
export type Update = { current: string; latest: string | null; downloadPage: string }
/** kitchenProblem: mutfak fişi çıkmıyorsa nedeni. */
export type Printing = { canPrintBill: boolean; kitchenProblem: string | null }
/** Seçilmemiş yazıcı null olur, o fiş basılmaz. */
export type Printers = { printers: string[]; kitchen: string | null; bill: string | null }
export type Pairing = { url: string; qrImage: string; expiresAt: number }
export type RecoveryResult = { recoveryCode: string; adminToken: string }
