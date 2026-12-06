import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, it, vi } from 'vitest';
import { PlatformSubscription, useContractList } from './contract-forms';
const plan={id:1,name:'Gói A',fee_amount:100,currency:'VND',billing_cycle:'MONTHLY',terms:'Điều khoản phiên bản A',terms_version:'1',terms_hash:'hash1',selection_hash:'quote1',max_venues:2,max_staff:3};

it('shows terms and quotas, requires explicit consent and clears it when the quote changes',async()=>{
  const user=userEvent.setup();const save=vi.fn();
  const {rerender}=render(<PlatformSubscription plans={[plan]} onSave={save}/>);
  await user.click(screen.getByRole('button',{name:'Đăng ký hợp đồng nền tảng'}));
  await user.selectOptions(screen.getByLabelText('Gói dịch vụ'),'1');
  expect(screen.getByText('Điều khoản phiên bản A')).toBeTruthy();
  expect(screen.getByText(/Tối đa 2 cơ sở/)).toBeTruthy();
  const checkbox=screen.getByRole('checkbox');expect(checkbox.required).toBe(true);
  await user.click(checkbox);expect(checkbox.checked).toBe(true);
  rerender(<PlatformSubscription plans={[{...plan,fee_amount:200,selection_hash:'quote2'}]} onSave={save}/>);
  expect(screen.getByRole('checkbox').checked).toBe(false);
  expect(save).not.toHaveBeenCalled();
});

it('filters and paginates contracts without dropping search matches on later pages',async()=>{
  const rows=Array.from({length:12},(_,i)=>({id:i+1,name:'owner'+(i+1),status:i===11?'EXPIRED':'ACTIVE'}));
  function List(){const list=useContractList(rows,row=>row.id+' '+row.name);return <>{list.controls}<ul>{list.items.map(row=><li key={row.id}>{row.name}</li>)}</ul>{list.pagination}</>;}
  render(<List/>);const user=userEvent.setup();
  expect(screen.queryByText('owner12')).toBeNull();
  await user.click(screen.getByRole('button',{name:'Sau'}));expect(screen.getByText('owner12')).toBeTruthy();
  await user.type(screen.getByLabelText('Tìm trong danh sách'),'owner12');
  expect(screen.getAllByRole('listitem')).toHaveLength(1);
  await user.selectOptions(screen.getByLabelText('Lọc trạng thái danh sách'),'ACTIVE');
  expect(screen.queryAllByRole('listitem')).toHaveLength(0);
});
