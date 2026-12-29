import {
  IconBabyCarriage,
  IconBarbell,
  IconBeach,
  IconBed,
  IconBeer,
  IconBike,
  IconBook,
  IconBriefcase,
  IconBuildingBank,
  IconBulb,
  IconBus,
  IconCar,
  IconCash,
  IconChartLine,
  IconCoffee,
  IconCreditCard,
  IconDental,
  IconDeviceGamepad2,
  IconDeviceLaptop,
  IconDeviceMobile,
  IconDeviceTv,
  IconDroplet,
  IconFileText,
  IconFlame,
  IconGasStation,
  IconGift,
  IconHeart,
  IconHeartbeat,
  IconHome,
  IconKey,
  IconMovie,
  IconMusic,
  IconPackage,
  IconParking,
  IconPaw,
  IconPigMoney,
  IconPill,
  IconPizza,
  IconPlane,
  IconPlant,
  IconReceiptTax,
  IconSchool,
  IconScissors,
  IconShieldCheck,
  IconShirt,
  IconShoppingBag,
  IconShoppingCart,
  IconSofa,
  IconTag,
  IconTicket,
  IconTools,
  IconToolsKitchen2,
  IconTrain,
  IconWifi,
  type Icon,
} from '@tabler/icons-react'

/** An icon that the user can choose for a category. */
interface CategoryIconChoice {
  /** The name that is stored, which is the one of Tabler Icons. */
  name: string
  /** What the icon shows, as its accessible name. */
  label: string
  icon: Icon
}

/** The icons that the user can choose from, in the order of the form. Similar purposes stand together. */
export const categoryIconChoices: CategoryIconChoice[] = [
  { name: 'home', label: 'Haus', icon: IconHome },
  { name: 'key', label: 'Schlüssel', icon: IconKey },
  { name: 'sofa', label: 'Sofa', icon: IconSofa },
  { name: 'bed', label: 'Bett', icon: IconBed },
  { name: 'tools', label: 'Werkzeug', icon: IconTools },
  { name: 'plant', label: 'Pflanze', icon: IconPlant },
  { name: 'bulb', label: 'Glühbirne', icon: IconBulb },
  { name: 'flame', label: 'Flamme', icon: IconFlame },
  { name: 'droplet', label: 'Wassertropfen', icon: IconDroplet },
  { name: 'wifi', label: 'WLAN', icon: IconWifi },
  { name: 'device-mobile', label: 'Handy', icon: IconDeviceMobile },
  { name: 'device-laptop', label: 'Laptop', icon: IconDeviceLaptop },
  { name: 'device-tv', label: 'Fernseher', icon: IconDeviceTv },
  { name: 'shopping-cart', label: 'Einkaufswagen', icon: IconShoppingCart },
  { name: 'shopping-bag', label: 'Einkaufstasche', icon: IconShoppingBag },
  { name: 'package', label: 'Paket', icon: IconPackage },
  { name: 'shirt', label: 'T-Shirt', icon: IconShirt },
  { name: 'scissors', label: 'Schere', icon: IconScissors },
  { name: 'gift', label: 'Geschenk', icon: IconGift },
  { name: 'tools-kitchen-2', label: 'Besteck', icon: IconToolsKitchen2 },
  { name: 'pizza', label: 'Pizza', icon: IconPizza },
  { name: 'coffee', label: 'Kaffee', icon: IconCoffee },
  { name: 'beer', label: 'Bier', icon: IconBeer },
  { name: 'car', label: 'Auto', icon: IconCar },
  { name: 'gas-station', label: 'Zapfsäule', icon: IconGasStation },
  { name: 'parking', label: 'Parkplatz', icon: IconParking },
  { name: 'bus', label: 'Bus', icon: IconBus },
  { name: 'train', label: 'Zug', icon: IconTrain },
  { name: 'bike', label: 'Fahrrad', icon: IconBike },
  { name: 'plane', label: 'Flugzeug', icon: IconPlane },
  { name: 'beach', label: 'Strand', icon: IconBeach },
  { name: 'ticket', label: 'Eintrittskarte', icon: IconTicket },
  { name: 'movie', label: 'Film', icon: IconMovie },
  { name: 'music', label: 'Musiknote', icon: IconMusic },
  { name: 'device-gamepad-2', label: 'Spielecontroller', icon: IconDeviceGamepad2 },
  { name: 'barbell', label: 'Hantel', icon: IconBarbell },
  { name: 'book', label: 'Buch', icon: IconBook },
  { name: 'school', label: 'Doktorhut', icon: IconSchool },
  { name: 'heartbeat', label: 'Herzschlag', icon: IconHeartbeat },
  { name: 'pill', label: 'Tablette', icon: IconPill },
  { name: 'dental', label: 'Zahn', icon: IconDental },
  { name: 'baby-carriage', label: 'Kinderwagen', icon: IconBabyCarriage },
  { name: 'paw', label: 'Pfote', icon: IconPaw },
  { name: 'heart', label: 'Herz', icon: IconHeart },
  { name: 'shield-check', label: 'Schutzschild', icon: IconShieldCheck },
  { name: 'cash', label: 'Geldschein', icon: IconCash },
  { name: 'pig-money', label: 'Sparschwein', icon: IconPigMoney },
  { name: 'chart-line', label: 'Kursverlauf', icon: IconChartLine },
  { name: 'credit-card', label: 'Kreditkarte', icon: IconCreditCard },
  { name: 'building-bank', label: 'Bank', icon: IconBuildingBank },
  { name: 'receipt-tax', label: 'Steuerbeleg', icon: IconReceiptTax },
  { name: 'briefcase', label: 'Aktentasche', icon: IconBriefcase },
  { name: 'file-text', label: 'Dokument', icon: IconFileText },
  { name: 'tag', label: 'Etikett', icon: IconTag },
]

/** Which icon a {@link CategoryIcon} shows. */
interface CategoryIconProps {
  /** The stored name of the icon. */
  name: string
  /** The width and height in pixels. */
  size?: number
}

/**
 * Shows the icon of a category, or the neutral label for a name that is not among {@link categoryIconChoices}. It is
 * hidden from screen readers, so the category's name must be beside it or in the accessible name of what contains it.
 *
 * @param props - The icon's name and size.
 * @returns The icon in the colour of the text.
 */
export function CategoryIcon({ name, size = 18 }: CategoryIconProps) {
  const Icon = categoryIconChoices.find((choice) => choice.name === name)?.icon ?? IconTag
  return <Icon size={size} aria-hidden="true" style={{ flexShrink: 0 }} />
}
