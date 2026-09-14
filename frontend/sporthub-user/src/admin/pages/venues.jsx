import { Link } from 'react-router-dom';
import { Clock, MapPin, Plus, LandPlot } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { PageHeader, Stars, StatusBadge, venueStatusMeta } from '@/components/shared';
import { courts, facilities, findUser, sports, venues } from '@/services/mock-data';
export default function VenuesPage() {
    return (<>
      <PageHeader title="Cơ sở & Sân" description={`${venues.length} cơ sở · ${courts.length} sân · ${sports.length} môn thể thao`}>
        <Button>
          <Plus className="size-4"/> Thêm cơ sở
        </Button>
      </PageHeader>

      <div className="flex flex-col gap-3 md:flex-row md:items-center">
        <Input placeholder="Tìm theo tên hoặc địa chỉ..." className="bg-card md:max-w-xs" aria-label="Tìm cơ sở"/>
        <Select defaultValue="all" items={{ all: 'Tất cả môn', ...Object.fromEntries(sports.map((s) => [s.code, s.name])) }}>
          <SelectTrigger className="bg-card md:w-44" aria-label="Lọc theo môn">
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="all">Tất cả môn</SelectItem>
            {sports.map((s) => (<SelectItem key={s.id} value={s.code}>
                {s.name}
              </SelectItem>))}
          </SelectContent>
        </Select>
        <Select defaultValue="all" items={{ all: 'Tất cả trạng thái', active: 'Hoạt động', inactive: 'Tạm ngưng', pending: 'Chờ duyệt' }}>
          <SelectTrigger className="bg-card md:w-44" aria-label="Lọc theo trạng thái">
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="all">Tất cả trạng thái</SelectItem>
            <SelectItem value="active">Hoạt động</SelectItem>
            <SelectItem value="inactive">Tạm ngưng</SelectItem>
            <SelectItem value="pending">Chờ duyệt</SelectItem>
          </SelectContent>
        </Select>
      </div>

      <section className="grid gap-4 md:grid-cols-2 xl:grid-cols-3" aria-label="Danh sách cơ sở">
        {venues.map((v) => {
            const owner = findUser(v.ownerId);
            const venueCourts = courts.filter((c) => c.venueId === v.id);
            const sportNames = Array.from(new Set(venueCourts.map((c) => sports.find((s) => s.id === c.sportId)?.name)));
            const meta = venueStatusMeta[v.status];
            return (<Card key={v.id} className="group overflow-hidden pt-0">
              <Link to={`/admin/venues/${v.id}`} className="relative block aspect-[16/9] overflow-hidden">
                <img src={v.image} alt={v.name} className="size-full object-cover transition-transform duration-300 group-hover:scale-105"/>
                <div className="absolute left-3 top-3">
                  <StatusBadge tone={meta.tone} className="bg-card/95 backdrop-blur">
                    {meta.label}
                  </StatusBadge>
                </div>
              </Link>
              <CardContent className="flex flex-col gap-3">
                <div className="flex flex-col gap-1">
                  <Link to={`/admin/venues/${v.id}`} className="text-base font-semibold leading-tight hover:underline">
                    {v.name}
                  </Link>
                  <span className="flex items-center gap-1 text-xs text-muted-foreground">
                    <MapPin className="size-3.5"/> {v.address}, {v.district}
                  </span>
                </div>
                <div className="flex flex-wrap gap-1.5">
                  {sportNames.map((s) => (<span key={s} className="rounded-md bg-accent px-2 py-0.5 text-xs font-medium text-accent-foreground">
                      {s}
                    </span>))}
                  {sportNames.length === 0 && <span className="text-xs text-muted-foreground">Chưa có sân</span>}
                </div>
                <div className="grid grid-cols-3 gap-2 border-t pt-3 text-xs">
                  <div className="flex flex-col">
                    <span className="text-muted-foreground">Số sân</span>
                    <span className="flex items-center gap-1 font-mono font-semibold">
                      <LandPlot className="size-3.5 text-muted-foreground"/> {v.courtCount}
                    </span>
                  </div>
                  <div className="flex flex-col">
                    <span className="text-muted-foreground">Giờ mở</span>
                    <span className="flex items-center gap-1 font-mono font-semibold">
                      <Clock className="size-3.5 text-muted-foreground"/> {v.openTime}–{v.closeTime}
                    </span>
                  </div>
                  <div className="flex flex-col">
                    <span className="text-muted-foreground">Đánh giá</span>
                    {v.reviewCount > 0 ? (<span className="flex items-center gap-1">
                        <Stars value={v.rating}/>
                        <span className="font-mono font-semibold">{v.rating.toFixed(1)}</span>
                      </span>) : (<span className="text-muted-foreground">Chưa có</span>)}
                  </div>
                </div>
                <div className="flex items-center justify-between text-xs text-muted-foreground">
                  <span>Chủ sở hữu: <span className="font-medium text-foreground">{owner?.fullName}</span></span>
                  <span>{v.facilityIds.length}/{facilities.length} tiện ích</span>
                </div>
              </CardContent>
            </Card>);
        })}
      </section>
    </>);
}
