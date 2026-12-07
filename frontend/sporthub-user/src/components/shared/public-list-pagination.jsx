import { useEffect, useState } from 'react';
import { Button } from '@/components/ui/button';

const PAGE_SIZE = 12;

export function usePublicListPage(results) {
  const [page, setPage] = useState(1);
  const totalPages = Math.max(1, Math.ceil(results.length / PAGE_SIZE));
  const currentPage = Math.min(page, totalPages);
  const start = (currentPage - 1) * PAGE_SIZE;

  useEffect(() => {
    setPage((previous) => Math.min(previous, totalPages));
  }, [totalPages]);

  return {
    currentPage,
    totalPages,
    items: results.slice(start, start + PAGE_SIZE),
    setPage,
  };
}

export function PublicListPagination({ label, currentPage, totalPages, setPage }) {
  return (
    <nav aria-label={label} className="flex items-center justify-center gap-3 pt-4">
      <Button disabled={currentPage <= 1} onClick={() => setPage(currentPage - 1)}>
        Trước
      </Button>
      <span aria-live="polite">
        Trang {currentPage} / {totalPages}
      </span>
      <Button disabled={currentPage >= totalPages} onClick={() => setPage(currentPage + 1)}>
        Sau
      </Button>
    </nav>
  );
}
