import { useParams, Link } from 'react-router-dom';
import { MapPin, Clock, Phone, ChevronRight } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { venues, courts, sports, facilities } from '@/services/mock-data';

export default function UserVenueDetailPage() {
  const { id } = useParams();
  const venue = venues.find((v) => v.id === Number(id)) || venues[0];
  const venueCourts = courts.filter((c) => c.venueId === venue.id);

  return (
    <div className="py-8 bg-background">
      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8 space-y-6">
        
        {/* Breadcrumb */}
        <div className="flex items-center gap-2 text-xs text-muted-foreground">
          <Link to="/" className="hover:text-foreground">Khám phá</Link>
          <ChevronRight className="size-3" />
          <Link to="/venues" className="hover:text-foreground">Danh sách cơ sở</Link>
          <ChevronRight className="size-3" />
          <span className="font-semibold text-foreground">{venue.name}</span>
        </div>

        {/* Venue Title & Info */}
        <div className="space-y-1.5">
          <h1 className="text-3xl font-extrabold tracking-tight text-foreground">{venue.name}</h1>
          <p className="text-xs text-muted-foreground max-w-2xl">{venue.description}</p>
        </div>

        {/* Hero Gallery Grid */}
        <div className="grid grid-cols-1 md:grid-cols-12 gap-6">
          <div className="md:col-span-8 aspect-[16/10] rounded-2xl overflow-hidden border border-border shadow-xs relative bg-muted">
            <img src={venue.image} alt={venue.name} className="size-full object-cover" />
            <div className="absolute top-4 left-4 bg-black/70 backdrop-blur-md rounded-full px-3 py-1 text-xs font-bold text-white border border-white/20">
              PLAY MOVE BELONG
            </div>
          </div>

          <div className="md:col-span-4 space-y-4 flex flex-col justify-center">
            <Card className="rounded-2xl border-border bg-card shadow-xs">
              <CardContent className="p-6 space-y-4 text-xs">
                <div className="space-y-1.5">
                  <span className="font-bold text-muted-foreground uppercase tracking-wider block text-[10px]">Địa chỉ</span>
                  <p className="font-medium text-foreground flex items-start gap-2">
                    <MapPin className="size-4 text-muted-foreground shrink-0 mt-0.5" />
                    {venue.address}
                  </p>
                </div>

                <div className="space-y-1.5 border-t border-border pt-3">
                  <span className="font-bold text-muted-foreground uppercase tracking-wider block text-[10px]">Giờ mở cửa</span>
                  <p className="font-medium text-foreground flex items-center gap-2">
                    <Clock className="size-4 text-muted-foreground shrink-0" />
                    {venue.openTime} – {venue.closeTime} (Hằng ngày)
                  </p>
                </div>

                <div className="space-y-1.5 border-t border-border pt-3">
                  <span className="font-bold text-muted-foreground uppercase tracking-wider block text-[10px]">Điện thoại</span>
                  <p className="font-semibold text-foreground flex items-center gap-2 font-mono">
                    <Phone className="size-4 text-muted-foreground shrink-0" />
                    {venue.phone}
                  </p>
                </div>
              </CardContent>
            </Card>

            <Card className="rounded-2xl border-border bg-card shadow-xs">
              <CardContent className="p-5 text-xs space-y-2">
                <span className="font-bold text-muted-foreground uppercase tracking-wider block text-[10px]">Tiện ích cơ sở</span>
                <div className="flex flex-wrap gap-1.5">
                  {venue.facilityIds.map((fid) => {
                    const fac = facilities.find((f) => f.id === fid);
                    return (
                      <span key={fid} className="rounded-full bg-muted/80 border border-border px-3 py-1 font-semibold text-foreground text-[11px]">
                        ✓ {fac?.name}
                      </span>
                    );
                  })}
                </div>
              </CardContent>
            </Card>
          </div>
        </div>

        {/* Section: Các sân tại cơ sở */}
        <div className="space-y-4 pt-6 border-t border-border">
          <div className="flex items-center justify-between">
            <h2 className="text-xl font-bold tracking-tight text-foreground">Các sân tại cơ sở</h2>
            <span className="text-xs text-muted-foreground font-mono">{venueCourts.length} sân có sẵn</span>
          </div>

          <div className="grid grid-cols-1 md:grid-cols-3 gap-6">
            {venueCourts.map((court) => {
              const sport = sports.find((s) => s.id === court.sportId);
              return (
                <Card key={court.id} className="rounded-2xl border-border bg-card shadow-xs hover:shadow-md hover:border-foreground/30 transition-all duration-200 overflow-hidden group">
                  <div className="aspect-[16/10] overflow-hidden relative bg-muted">
                    <img src={court.image} alt={court.name} className="size-full object-cover transition-transform duration-300 group-hover:scale-105" />
                  </div>
                  <CardContent className="p-4 space-y-3">
                    <div>
                      <h3 className="font-bold text-base text-foreground truncate">{court.name}</h3>
                      <div className="flex items-center gap-2 text-xs text-muted-foreground mt-1">
                        <span>🏸 {sport?.name}</span>
                        <span>• {court.indoor ? 'Trong nhà' : 'Ngoài trời'}</span>
                        <span>• {court.capacity}</span>
                      </div>
                    </div>

                    <div className="flex items-center justify-between border-t border-border pt-3">
                      <span className="text-xs text-muted-foreground">Từ <strong className="text-foreground font-mono text-sm">80.000đ/giờ</strong></span>
                      <Button asChild size="sm" className="font-bold px-4 rounded-full bg-foreground text-background hover:bg-foreground/90">
                        <Link to={`/court-booking/${court.id}`}>Xem lịch trống</Link>
                      </Button>
                    </div>
                  </CardContent>
                </Card>
              );
            })}
          </div>
        </div>

      </div>
    </div>
  );
}
