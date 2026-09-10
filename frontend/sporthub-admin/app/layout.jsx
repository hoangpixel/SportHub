import { Analytics } from '@vercel/analytics/next';
import { Manrope, JetBrains_Mono } from 'next/font/google';
import { AppShell } from '@/components/app-shell';
import './globals.css';
const _manrope = Manrope({ subsets: ['latin', 'vietnamese'] });
const _jetbrainsMono = JetBrains_Mono({ subsets: ['latin', 'vietnamese'] });
export const metadata = {
    title: 'SportHub Admin — Quản lý đặt sân & giải đấu',
    description: 'Hệ thống quản lý cơ sở thể thao: đặt sân, lịch sân, giải đấu, đội bóng, thanh toán và đánh giá.',
    generator: 'v0.app',
    icons: {
        icon: [
            {
                url: '/cr71-removebg-preview.png',
                media: '(prefers-color-scheme: light)',
            },
            {
                url: '/cr7-dark.png',
                media: '(prefers-color-scheme: dark)',
            },
            {
                url: '/cr7-logo.png',
                type: 'image/svg+xml',
            },
        ],
        apple: '/cr7-logo.png',
    },
};
export const viewport = {
    colorScheme: 'light',
    themeColor: '#f6f7f2',
};
export default function RootLayout({ children, }) {
    return (<html lang="vi" className="bg-background">
      <body className="antialiased font-sans">
        <AppShell>{children}</AppShell>
        {process.env.NODE_ENV === 'production' && <Analytics />}
      </body>
    </html>);
}
