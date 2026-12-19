import AccountSidebar from './account-sidebar';
import './account-layout.css';
export default function AccountLayout({ children }) {
  return (
    <div data-account-layout className="py-8">
      <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
        <div className="grid min-w-0 gap-8 md:grid-cols-[256px_minmax(0,1fr)]">
          <AccountSidebar />
          <main className="min-w-0 space-y-6">{children}</main>
        </div>
      </div>
    </div>
  );
}
