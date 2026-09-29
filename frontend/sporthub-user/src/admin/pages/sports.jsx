import { Plus, Search, MoreHorizontal, Activity } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { PageHeader, StatusBadge } from '@/components/shared';
import { sports } from '@/services/mock-data';

export default function SportsPage() {
    return (
        <>
            <PageHeader title="Môn thể thao" description="Bảng sports">
                <Button>
                    <Plus className="size-4 mr-1" /> Thêm môn thể thao
                </Button>
            </PageHeader>

            <section className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
                <Card>
                    <CardContent className="flex items-center gap-3 p-6">
                        <span className="flex size-10 items-center justify-center rounded-lg bg-primary/20 text-primary">
                            <Activity className="size-5" />
                        </span>
                        <div className="flex flex-1 flex-col leading-tight">
                            <span className="text-sm font-semibold">Tổng số môn</span>
                            <span className="text-xs text-muted-foreground">Đang hoạt động</span>
                        </div>
                        <span className="font-mono text-xl font-semibold">{sports.length}</span>
                    </CardContent>
                </Card>
            </section>

            <Card>
                <CardHeader className="flex-col gap-3 md:flex-row md:items-center md:justify-between">
                    <div>
                        <CardTitle>Danh sách môn thể thao</CardTitle>
                        <CardDescription>Quản lý các môn thể thao được hỗ trợ trên hệ thống</CardDescription>
                    </div>
                    <div className="flex items-center gap-2">
                        <div className="relative">
                            <Search className="absolute left-2.5 top-2.5 size-4 text-muted-foreground" />
                            <Input placeholder="Tìm kiếm môn thể thao..." className="w-full min-w-[250px] pl-9" />
                        </div>
                    </div>
                </CardHeader>
                <CardContent className="p-0">
                    <Table>
                        <TableHeader>
                            <TableRow>
                                <TableHead className="w-16 text-center">ID</TableHead>
                                <TableHead>Tên môn</TableHead>
                                <TableHead>Mã</TableHead>
                                <TableHead>Biểu tượng</TableHead>
                                <TableHead>Trạng thái</TableHead>
                                <TableHead className="w-14 text-center"></TableHead>
                            </TableRow>
                        </TableHeader>
                        <TableBody>
                            {sports.map((s) => (
                                <TableRow key={s.id}>
                                    <TableCell className="text-center font-mono text-muted-foreground">{s.id}</TableCell>
                                    <TableCell className="font-semibold">{s.name}</TableCell>
                                    <TableCell className="font-mono text-xs">{s.code}</TableCell>
                                    <TableCell>
                                        <span className="flex size-8 items-center justify-center rounded bg-muted text-lg">
                                            {s.icon}
                                        </span>
                                    </TableCell>
                                    <TableCell>
                                        <StatusBadge status="ACTIVE" label="Đang hoạt động" />
                                    </TableCell>
                                    <TableCell>
                                        <Button variant="ghost" size="icon">
                                            <MoreHorizontal className="size-4" />
                                        </Button>
                                    </TableCell>
                                </TableRow>
                            ))}
                            {sports.length === 0 && (
                                <TableRow>
                                    <TableCell colSpan={6} className="h-32 text-center text-muted-foreground">
                                        Không tìm thấy môn thể thao nào.
                                    </TableCell>
                                </TableRow>
                            )}
                        </TableBody>
                    </Table>
                </CardContent>
            </Card>
        </>
    );
}
