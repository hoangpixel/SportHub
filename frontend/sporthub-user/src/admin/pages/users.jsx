import { useEffect, useMemo, useRef, useState } from 'react';
import { hasPermission, getAuthClaims } from '@/services/authz';
import { sameAssignments } from '@/services/access-control-ui';
import {
  Ban,
  Camera,
  Check,
  ChevronLeft,
  ChevronRight,
  Loader2,
  Pencil,
  Plus,
  RotateCcw,
  Search,
  ShieldCheck,
  UserCog,
} from 'lucide-react';
import Swal from 'sweetalert2';

import { Button } from '@/components/ui/button';
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
} from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';

import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';

import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';

import {
  Avatar,
  AvatarFallback,
  AvatarImage,
} from '@/components/ui/avatar';

import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';

import {
  PageHeader,
  StatusBadge,
} from '@/components/shared';

import { cn } from '@/services/utils';
import { getRoles } from '@/services/accessControlService';

import {
  createAdminUser,
  deactivateAdminUser,
  getAdminUsers,
  getAdminUserById,
  updateAdminUser,
  updateAdminUserAvatar,
  updateAdminUserRoles,
  updateAdminUserStatus,
} from '@/services/adminUserService';

import {
  showErrorAlert,
  showToast,
} from '@/services/toast';

// ==========================================
// ROLE META
// ==========================================
const roleMeta = {
  ADMIN: {
    label: 'Quản trị',
    className: 'bg-primary text-primary-foreground',
    desc: 'Quản trị theo quyền được cấp; quyền chốt mùa cấp riêng',
  },

  OWNER: {
    label: 'Chủ sân',
    className: 'bg-warning text-warning-foreground',
    desc: 'Quản lý cơ sở và sân',
  },

  STAFF: {
    label: 'Nhân viên',
    className: 'bg-info text-info-foreground',
    desc: 'Hỗ trợ vận hành',
  },

  USER: {
    label: 'Khách hàng',
    className: 'bg-muted text-muted-foreground',
    desc: 'Đặt sân, đội và giải đấu',
  },
};

const emptyUserForm = {
  username: '',
  email: '',
  password: '',
  fullName: '',
  phone: '',
  gender: '',
  dateOfBirth: '',
  city: '',
  address: '',
  status: 'ACTIVE',
  role: 'USER',
};

const initials = (name = '') => {
  const value = name.trim();

  if (!value) {
    return 'U';
  }

  return value
    .split(/\s+/)
    .slice(-2)
    .map((part) => part[0])
    .join('')
    .toUpperCase();
};

const emptyToNull = (value) => {
  if (
    value === undefined ||
    value === null ||
    value === ''
  ) {
    return null;
  }

  return value;
};

export default function UsersPage() {
  const [users, setUsers] = useState([]);
  const [roles, setRoles] = useState([]);

  const [search, setSearch] = useState('');
  const [keyword, setKeyword] = useState('');

  const [page, setPage] = useState(0);
  const [totalPages, setTotalPages] =
    useState(0);
  const [totalElements, setTotalElements] =
    useState(0);

  const [loading, setLoading] =
    useState(true);
  const [saving, setSaving] =
    useState(false);

  // USER FORM
  const [formOpen, setFormOpen] =
    useState(false);

  const [editingUser, setEditingUser] =
    useState(null);

  const [userForm, setUserForm] =
    useState(emptyUserForm);

  const [avatarFile, setAvatarFile] =
    useState(null);

  const [avatarPreview, setAvatarPreview] =
    useState('');

  // ROLE MODAL
  const [roleUser, setRoleUser] =
    useState(null);

  const [selectedRoles, setSelectedRoles] =
    useState([]);

  const [savingRoles, setSavingRoles] =
    useState(false);

  const pageSize = 10;

  const canCreateUser = hasPermission('CREATE_USER');
  const canUpdateUser = hasPermission('UPDATE_USER');
  const canDeleteUser = hasPermission('DELETE_USER');
  const canUpdateUserStatus = hasPermission('UPDATE_USER_STATUS');
  const roleSaveLock=useRef(false), roleRead=useRef(0);
  const [rolesDenied,setRolesDenied]=useState(false);
  const canUpdateUserRoles = hasPermission('UPDATE_USER_ROLES')&&!rolesDenied;

  // ==========================================
  // LOAD ROLES
  // ==========================================
  const loadRoles = async () => {
    try {
      const response = await getRoles();

      setRoles(response.data || []);
    } catch (error) {
      console.error(
        'Lỗi tải role:',
        { status: error.response?.status, code: error.code }
      );
    }
  };

  // ==========================================
  // LOAD USERS
  // ==========================================
  const loadUsers = async () => {
    try {
      setLoading(true);

      const response =
        await getAdminUsers(
          keyword,
          page,
          pageSize
        );

      const data = response.data;

      setUsers(data.content || []);
      setTotalPages(
        data.totalPages || 0
      );
      setTotalElements(
        data.totalElements || 0
      );
    } catch (error) {
      console.error(
        'Lỗi tải danh sách user:',
        { status: error.response?.status, code: error.code }
      );

      showErrorAlert(
        'Không thể tải người dùng',
        error.response?.data?.message ||
        'Đã xảy ra lỗi khi tải danh sách tài khoản.'
      );
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadRoles();
  }, []);

  useEffect(() => {
    loadUsers();
  }, [keyword, page]);

  // ==========================================
  // SEARCH DEBOUNCE
  // ==========================================
  useEffect(() => {
    const timer = setTimeout(() => {
      setPage(0);
      setKeyword(search.trim());
    }, 400);

    return () => clearTimeout(timer);
  }, [search]);

  // ==========================================
  // ROLE COUNTS
  // ==========================================
  const roleCounts = useMemo(() => {
    const result = {};

    roles.forEach((role) => {
      result[role.name] =
        role.userCount || 0;
    });

    return result;
  }, [roles]);

  // ==========================================
  // FORM CHANGE
  // ==========================================
  const updateForm = (name, value) => {
    setUserForm((current) => ({
      ...current,
      [name]: value,
    }));
  };

  // ==========================================
  // OPEN CREATE
  // ==========================================
  const openCreate = () => {
    setEditingUser(null);
    setUserForm(emptyUserForm);

    setAvatarFile(null);
    setAvatarPreview('');

    setFormOpen(true);
  };

  // ==========================================
  // OPEN EDIT
  // ==========================================
  const openEdit = (user) => {
    setEditingUser(user);

    setUserForm({
      username: user.username || '',
      email: user.email || '',
      password: '',
      fullName: user.fullName || '',
      phone: user.phone || '',
      gender: user.gender || '',
      dateOfBirth:
        user.dateOfBirth || '',
      city: user.city || '',
      address: user.address || '',
      status:
        user.status || 'ACTIVE',
      role:
        user.roles?.[0] || 'USER',
    });

    setAvatarFile(null);

    setAvatarPreview(
      user.avatarUrl || ''
    );

    setFormOpen(true);
  };

  // ==========================================
  // CLOSE FORM
  // ==========================================
  const closeForm = () => {
    if (saving) {
      return;
    }

    if (
      avatarPreview?.startsWith(
        'blob:'
      )
    ) {
      URL.revokeObjectURL(
        avatarPreview
      );
    }

    setFormOpen(false);
    setEditingUser(null);
    setUserForm(emptyUserForm);
    setAvatarFile(null);
    setAvatarPreview('');
  };

  // ==========================================
  // SELECT AVATAR
  // ==========================================
  const handleSelectAvatar = (
    event
  ) => {
    const file =
      event.target.files?.[0];

    if (!file) {
      return;
    }

    if (
      !['image/jpeg', 'image/png', 'image/webp'].includes(file.type) || file.size > 5 * 1024 * 1024
    ) {
      showErrorAlert(
        'File không hợp lệ',
        'Chọn ảnh JPG, PNG hoặc WEBP không quá 5MB.'
      );

      event.target.value = '';
      return;
    }

    if (
      avatarPreview?.startsWith(
        'blob:'
      )
    ) {
      URL.revokeObjectURL(
        avatarPreview
      );
    }

    const previewUrl =
      URL.createObjectURL(file);

    setAvatarFile(file);
    setAvatarPreview(previewUrl);
  };

  // ==========================================
  // CREATE / UPDATE USER
  // ==========================================
  const handleSubmitUser = async (
    event
  ) => {
    event.preventDefault();

    if (!userForm.username.trim()) {
      showErrorAlert(
        'Thiếu thông tin',
        'Username không được để trống.'
      );
      return;
    }

    if (!userForm.email.trim()) {
      showErrorAlert(
        'Thiếu thông tin',
        'Email không được để trống.'
      );
      return;
    }

    if (
      !editingUser &&
      userForm.password.length < 8
    ) {
      showErrorAlert(
        'Mật khẩu không hợp lệ',
        'Mật khẩu phải có ít nhất 8 ký tự.'
      );
      return;
    }

    try {
      setSaving(true);

      let savedUser;

      // ============================
      // UPDATE
      // ============================
      if (editingUser) {
        const payload = {
          username:
            userForm.username.trim(),

          email:
            userForm.email.trim(),

          fullName: emptyToNull(
            userForm.fullName.trim()
          ),

          phone: emptyToNull(
            userForm.phone.trim()
          ),

          gender: emptyToNull(
            userForm.gender
          ),

          dateOfBirth:
            emptyToNull(
              userForm.dateOfBirth
            ),

          city: emptyToNull(
            userForm.city.trim()
          ),

          address: emptyToNull(
            userForm.address.trim()
          ),
        };

        const response =
          await updateAdminUser(
            editingUser.id,
            payload
          );

        savedUser = response.data;
      }

      // ============================
      // CREATE
      // ============================
      else {
        if(userForm.role&&userForm.role!=='USER'){
          const approval=await Swal.fire({icon:'warning',title:'Xác nhận vai trò cho tài khoản mới',text:`Vai trò ${userForm.role} có thể có quyền quản trị. Chỉ tiếp tục khi việc cấp vai trò này đã được phê duyệt.`,showCancelButton:true,confirmButtonText:'Xác nhận tạo',cancelButtonText:'Hủy'});
          if(!approval.isConfirmed)return;
        }
        const payload = {
          username:
            userForm.username.trim(),

          email:
            userForm.email.trim(),

          password:
            userForm.password,

          fullName: emptyToNull(
            userForm.fullName.trim()
          ),

          phone: emptyToNull(
            userForm.phone.trim()
          ),

          gender: emptyToNull(
            userForm.gender
          ),

          dateOfBirth:
            emptyToNull(
              userForm.dateOfBirth
            ),

          city: emptyToNull(
            userForm.city.trim()
          ),

          address: emptyToNull(
            userForm.address.trim()
          ),

          status:
            userForm.status ||
            'ACTIVE',

          roles: [
            userForm.role ||
            'USER',
          ],
        };

        const response =
          await createAdminUser(
            payload
          );

        savedUser = response.data;
      }

      // ============================
      // AVATAR
      // ============================
      if (
        avatarFile &&
        savedUser?.id
      ) {
        await updateAdminUserAvatar(
          savedUser.id,
          avatarFile
        );
      }

      showToast(
        editingUser
          ? 'Cập nhật người dùng thành công'
          : 'Tạo người dùng thành công'
      );

      closeForm();

      await Promise.all([
        loadUsers(),
        loadRoles(),
      ]);
    } catch (error) {
      console.error(
        'Lỗi lưu người dùng:',
        { status: error.response?.status, code: error.code }
      );

      showErrorAlert(
        'Không thể lưu người dùng',
        error.response?.data?.message ||
        'Dữ liệu không hợp lệ.'
      );
    } finally {
      setSaving(false);
    }
  };

  // ==========================================
  // OPEN ROLE MODAL
  // ==========================================
  const openRoleModal = async (user) => {
    if(!canUpdateUserRoles||roleSaveLock.current)return;
    if(String(getAuthClaims().userId)===String(user.id)){showErrorAlert('Không thể tự đổi vai trò','Cần một người có thẩm quyền khác cập nhật vai trò cho bạn.');return;}
    const revision=++roleRead.current;
    try {
      const result=await getAdminUserById(user.id);
      if(revision!==roleRead.current)return;
      setRoleUser(result.data);setSelectedRoles([...(result.data.roles||[])]);
    }catch(error){setRoleUser(null);if([401,403].includes(error.response?.status)){setRolesDenied(true);setUsers([]);}showErrorAlert('Không thể tải vai trò','Hãy kiểm tra quyền hiện tại và thử lại.');}
  };
  // ==========================================
  // TOGGLE ROLE
  // ==========================================
  const toggleRole = (
    roleName
  ) => {
    setSelectedRoles(
      (current) =>
        current.includes(roleName)
          ? current.filter(
            (item) =>
              item !== roleName
          )
          : [
            ...current,
            roleName,
          ]
    );
  };

  // ==========================================
  // SAVE ROLES
  // ==========================================
  const handleSaveRoles = async () => {
    if(roleSaveLock.current||!canUpdateUserRoles||!roleUser||!selectedRoles.length)return;
    if(String(getAuthClaims().userId)===String(roleUser.id))return;
    roleSaveLock.current=true;setSavingRoles(true);
    try {
      const answer=await Swal.fire({icon:'warning',title:'Xác nhận thay đổi vai trò',text:`Tài khoản ${roleUser.username} sẽ có các vai trò: ${selectedRoles.join(', ')}. Quyền nhạy cảm có thể thay đổi theo vai trò được gán.`,showCancelButton:true,confirmButtonText:'Xác nhận cập nhật',cancelButtonText:'Hủy'});
      if(!answer.isConfirmed)return;
      const fresh=await getAdminUserById(roleUser.id);
      if(!sameAssignments(fresh.data.roles,roleUser.roles))throw new Error('Vai trò đã thay đổi. Hãy đóng và mở lại hộp thoại trước khi lưu.');
      await updateAdminUserRoles(roleUser.id,[...selectedRoles],fresh.data.roles);
      showToast(`Đã cập nhật vai trò cho ${roleUser.username}. Tài khoản này cần đăng xuất và đăng nhập lại để nhận quyền mới.`);
      setRoleUser(null);await Promise.all([loadUsers(),loadRoles()]);
    }catch(error){if([401,403].includes(error.response?.status)){setRolesDenied(true);setRoleUser(null);setUsers([]);}showErrorAlert('Không thể cập nhật vai trò',error.response?.data?.message||error.message||'Đã xảy ra lỗi.');}
    finally{roleSaveLock.current=false;setSavingRoles(false);}
  };
  // ==========================================
  // DEACTIVATE
  // ==========================================
  const handleDeactivate =
    async (user) => {
      const result =
        await Swal.fire({
          icon: 'warning',

          title:
            'Vô hiệu hóa tài khoản?',

          html: `
            Tài khoản <b>${user.username}</b>
            sẽ không thể đăng nhập cho đến khi
            được kích hoạt lại.
          `,

          showCancelButton: true,

          confirmButtonText:
            'Vô hiệu hóa',

          cancelButtonText: 'Hủy',

          customClass: { confirmButton: 'swal2-destructive-action' },

          reverseButtons: true,
        });

      if (
        !result.isConfirmed
      ) {
        return;
      }

      try {
        await deactivateAdminUser(
          user.id
        );

        showToast(
          'Đã vô hiệu hóa tài khoản'
        );

        await loadUsers();
      } catch (error) {
        showErrorAlert(
          'Không thể vô hiệu hóa',
          error.response?.data
            ?.message ||
          'Đã xảy ra lỗi.'
        );
      }
    };

  // ==========================================
  // ACTIVATE
  // ==========================================
  const handleActivate =
    async (user) => {
      try {
        await updateAdminUserStatus(
          user.id,
          'ACTIVE'
        );

        showToast(
          'Đã kích hoạt lại tài khoản'
        );

        await loadUsers();
      } catch (error) {
        showErrorAlert(
          'Không thể kích hoạt tài khoản',
          error.response?.data
            ?.message ||
          'Đã xảy ra lỗi.'
        );
      }
    };

  return (
    <>
      {/* ========================= */}
      {/* HEADER */}
      {/* ========================= */}
      <PageHeader
        title="Người dùng"
        description="users · user_profiles · roles · user_roles"
      >
        {canCreateUser && (
          <Button onClick={openCreate}>
            <Plus className="size-4" />
            Thêm người dùng
          </Button>
        )}
      </PageHeader>

      {/* ========================= */}
      {/* ROLE SUMMARY */}
      {/* ========================= */}
      <section
        className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4"
        aria-label="Vai trò"
      >
        {Object.entries(
          roleMeta
        ).map(
          ([
            roleName,
            meta,
          ]) => (
            <Card
              key={roleName}
            >
              <CardContent className="flex items-center gap-3">
                <span
                  className={cn(
                    'flex size-10 items-center justify-center rounded-lg',
                    meta.className
                  )}
                >
                  <ShieldCheck className="size-5" />
                </span>

                <div className="flex flex-1 flex-col leading-tight">
                  <span className="text-sm font-semibold">
                    {meta.label}
                  </span>

                  <span className="text-xs text-muted-foreground">
                    {meta.desc}
                  </span>
                </div>

                <span className="font-mono text-xl font-semibold">
                  {roleCounts[
                    roleName
                  ] || 0}
                </span>
              </CardContent>
            </Card>
          )
        )}
      </section>

      {/* ========================= */}
      {/* USER TABLE */}
      {/* ========================= */}
      <Card>
        <CardHeader className="flex-col gap-3 md:flex-row md:items-center md:justify-between">
          <div>
            <CardTitle>
              Danh sách tài khoản
            </CardTitle>

            <CardDescription>
              {totalElements}{' '}
              tài khoản
            </CardDescription>
          </div>

          <div className="relative">
            <Search className="pointer-events-none absolute left-2.5 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />

            <Input
              value={search}
              onChange={(event) =>
                setSearch(
                  event.target.value
                )
              }
              placeholder="Username hoặc email..."
              className="h-9 w-64 pl-8"
            />
          </div>
        </CardHeader>

        <CardContent className="p-0">
          {loading ? (
            <div className="flex min-h-64 items-center justify-center gap-2 text-muted-foreground">
              <Loader2 className="size-5 animate-spin text-primary" />

              <span className="text-sm">
                Đang tải người dùng...
              </span>
            </div>
          ) : users.length ===
            0 ? (
            <div className="py-14 text-center text-sm text-muted-foreground">
              Không tìm thấy người
              dùng.
            </div>
          ) : (
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead className="pl-4">
                    Người dùng
                  </TableHead>

                  <TableHead>
                    Liên hệ
                  </TableHead>

                  <TableHead>
                    Vai trò
                  </TableHead>

                  <TableHead>
                    Khu vực
                  </TableHead>

                  <TableHead>
                    Trạng thái
                  </TableHead>

                  <TableHead className="text-center">
                    Hành động
                  </TableHead>
                </TableRow>
              </TableHeader>

              <TableBody>
                {users.map(
                  (user) => (
                    <TableRow
                      key={user.id}
                    >
                      {/* USER */}
                      <TableCell className="pl-4">
                        <div className="flex items-center gap-3">
                          <Avatar>
                            {user.avatarUrl && (
                              <AvatarImage
                                src={
                                  user.avatarUrl
                                }
                                alt={
                                  user.fullName
                                }
                              />
                            )}

                            <AvatarFallback className="bg-accent text-[11px] font-semibold text-accent-foreground">
                              {initials(
                                user.fullName ||
                                user.username
                              )}
                            </AvatarFallback>
                          </Avatar>

                          <div className="flex flex-col leading-tight">
                            <span className="text-sm font-medium">
                              {user.fullName ||
                                user.username}
                            </span>

                            <span className="font-mono text-[11px] text-muted-foreground">
                              @
                              {
                                user.username
                              }{' '}
                              · #
                              {String(
                                user.id
                              ).padStart(
                                4,
                                '0'
                              )}
                            </span>
                          </div>
                        </div>
                      </TableCell>

                      {/* CONTACT */}
                      <TableCell>
                        <div className="flex flex-col leading-tight">
                          <span className="text-sm">
                            {
                              user.email
                            }
                          </span>

                          <span className="font-mono text-xs text-muted-foreground">
                            {user.phone ||
                              '—'}
                          </span>
                        </div>
                      </TableCell>

                      {/* ROLES */}
                      <TableCell>
                        <div className="flex flex-wrap gap-1">
                          {(
                            user.roles ||
                            []
                          ).map(
                            (role) => {
                              const meta =
                                roleMeta[
                                role
                                ];

                              return (
                                <span
                                  key={
                                    role
                                  }
                                  className={cn(
                                    'rounded-md px-2 py-0.5 text-[11px] font-medium',
                                    meta?.className ||
                                    'bg-muted text-muted-foreground'
                                  )}
                                >
                                  {meta?.label ||
                                    role}
                                </span>
                              );
                            }
                          )}
                        </div>
                      </TableCell>

                      {/* CITY */}
                      <TableCell className="text-sm text-muted-foreground">
                        {user.city ||
                          '—'}
                      </TableCell>

                      {/* STATUS */}
                      <TableCell>
                        {user.status ===
                          'ACTIVE' ? (
                          <StatusBadge tone="success">
                            Hoạt động
                          </StatusBadge>
                        ) : (
                          <StatusBadge tone="destructive">
                            Vô hiệu hóa
                          </StatusBadge>
                        )}
                      </TableCell>

                      {/* ACTION */}
                      <TableCell>
                        <div className="flex flex-wrap items-center justify-center gap-2">
                          {canUpdateUser && (
                            <Button size="sm" variant="outline" onClick={() => openEdit(user)}>
                              <Pencil className="size-4" />
                              Sửa
                            </Button>
                          )}

                          {canUpdateUserRoles && (
                            <Button size="sm" variant="outline" onClick={() => openRoleModal(user)}>
                              <UserCog className="size-4" />
                              Vai trò
                            </Button>
                          )}

                          {user.status === 'ACTIVE' ? (
                            canDeleteUser && (
                              <Button size="sm" variant="destructive" onClick={() => handleDeactivate(user)}>
                                <Ban className="size-4" />
                                Khóa
                              </Button>
                            )
                          ) : (
                            canUpdateUserStatus && (
                              <Button size="sm" variant="outline" onClick={() => handleActivate(user)}>
                                <RotateCcw className="size-4" />
                                Kích hoạt
                              </Button>
                            )
                          )}

                          {!canUpdateUser && !canUpdateUserRoles && !canDeleteUser && !canUpdateUserStatus && (
                            <span className="text-xs text-muted-foreground">Chỉ xem</span>
                          )}
                        </div>
                      </TableCell>
                    </TableRow>
                  )
                )}
              </TableBody>
            </Table>
          )}

          {/* PAGINATION */}
          {totalPages > 1 && (
            <div className="flex items-center justify-center gap-3 border-t p-4">
              <Button
                variant="outline"
                size="icon-sm"
                disabled={
                  page === 0
                }
                onClick={() =>
                  setPage(
                    (current) =>
                      Math.max(
                        current -
                        1,
                        0
                      )
                  )
                }
              >
                <ChevronLeft className="size-4" />
              </Button>

              <span className="text-xs font-semibold text-muted-foreground">
                Trang {page + 1} /{' '}
                {totalPages}
              </span>

              <Button
                variant="outline"
                size="icon-sm"
                disabled={
                  page >=
                  totalPages - 1
                }
                onClick={() =>
                  setPage(
                    (current) =>
                      current + 1
                  )
                }
              >
                <ChevronRight className="size-4" />
              </Button>
            </div>
          )}
        </CardContent>
      </Card>

      {/* ===================================== */}
      {/* CREATE / EDIT USER MODAL */}
      {/* ===================================== */}
      <Dialog
        open={formOpen}
        onOpenChange={(open) => {
          if (!open) {
            closeForm();
          }
        }}
      >
        <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-[620px]">
          <DialogHeader>
            <DialogTitle className="text-xl font-bold">
              {editingUser
                ? 'Chỉnh sửa người dùng'
                : 'Thêm mới người dùng'}
            </DialogTitle>

            <DialogDescription>
              {editingUser
                ? 'Cập nhật thông tin tài khoản và ảnh đại diện.'
                : 'Tạo tài khoản mới và chọn ảnh đại diện.'}
            </DialogDescription>
          </DialogHeader>

          <form
            onSubmit={
              handleSubmitUser
            }
            className="space-y-5 py-2"
          >
            {/* ================= */}
            {/* AVATAR */}
            {/* ================= */}
            {canUpdateUser && (
              <div className="space-y-2">
                <Label>
                  Ảnh đại diện
                </Label>

                <div className="flex flex-col gap-4 rounded-xl border bg-muted/20 p-4 sm:flex-row sm:items-center">
                  <div className="flex justify-center">
                    <Avatar className="size-24">
                      {avatarPreview && (
                        <AvatarImage
                          src={
                            avatarPreview
                          }
                          alt="Avatar preview"
                        />
                      )}

                      <AvatarFallback className="text-xl font-bold">
                        {initials(
                          userForm.fullName ||
                          userForm.username
                        )}
                      </AvatarFallback>
                    </Avatar>
                  </div>

                  <div className="flex flex-1 flex-col gap-2">
                    <input
                      id="user-avatar-input"
                      type="file"
                      accept="image/jpeg,image/png,image/webp"
                      className="hidden"
                      onChange={
                        handleSelectAvatar
                      }
                    />

                    <Button
                      type="button"
                      variant="outline"
                      className="w-fit"
                      onClick={() =>
                        document
                          .getElementById(
                            'user-avatar-input'
                          )
                          ?.click()
                      }
                    >
                      <Camera className="size-4" />

                      Chọn ảnh đại diện
                    </Button>

                    {avatarFile ? (
                      <p className="max-w-[350px] truncate text-xs font-medium">
                        {
                          avatarFile.name
                        }
                      </p>
                    ) : (
                      <p className="text-xs text-muted-foreground">
                        Chọn hình ảnh để
                        xem trước trước
                        khi lưu.
                      </p>
                    )}
                  </div>
                </div>
              </div>
            )}

            {/* ================= */}
            {/* USERNAME */}
            {/* ================= */}
            <div className="space-y-1.5">
              <Label htmlFor="username">
                Tên đăng nhập
                <span className="ml-1 text-destructive">
                  *
                </span>
              </Label>

              <Input
                id="username"
                disabled={Boolean(editingUser)}
                minLength={3}
                maxLength={100}
                value={
                  userForm.username
                }
                onChange={(event) =>
                  updateForm(
                    'username',
                    event.target.value
                  )
                }
                placeholder="VD: nguyenvana"
              />
            </div>

            {/* ================= */}
            {/* EMAIL */}
            {/* ================= */}
            <div className="space-y-1.5">
              <Label htmlFor="email">
                Email
                <span className="ml-1 text-destructive">
                  *
                </span>
              </Label>

              <Input
                id="email"
                disabled={Boolean(editingUser)}
                maxLength={150}
                type="email"
                value={
                  userForm.email
                }
                onChange={(event) =>
                  updateForm(
                    'email',
                    event.target.value
                  )
                }
                placeholder="example@gmail.com"
              />
            </div>

            {/* ================= */}
            {/* PASSWORD CREATE */}
            {/* ================= */}
            {!editingUser && (
              <div className="space-y-1.5">
                <Label htmlFor="password">
                  Mật khẩu
                  <span className="ml-1 text-destructive">
                    *
                  </span>
                </Label>

                <Input
                  id="password"
                  minLength={8}
                  maxLength={100}
                  type="password"
                  value={
                    userForm.password
                  }
                  onChange={(
                    event
                  ) =>
                    updateForm(
                      'password',
                      event.target
                        .value
                    )
                  }
                  placeholder="Tối thiểu 8 ký tự"
                />
              </div>
            )}

            {/* ================= */}
            {/* FULL NAME */}
            {/* ================= */}
            <div className="space-y-1.5">
              <Label htmlFor="fullName">
                Họ và tên
              </Label>

              <Input
                id="fullName"
                value={
                  userForm.fullName
                }
                onChange={(event) =>
                  updateForm(
                    'fullName',
                    event.target.value
                  )
                }
                placeholder="Nguyễn Văn A"
              />
            </div>

            {/* PHONE + GENDER */}
            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="phone">
                  Số điện thoại
                </Label>

                <Input
                  id="phone"
                  value={
                    userForm.phone
                  }
                  onChange={(
                    event
                  ) =>
                    updateForm(
                      'phone',
                      event.target
                        .value
                    )
                  }
                  placeholder="0912345678"
                />
              </div>

              <div className="space-y-1.5">
                <Label>
                  Giới tính
                </Label>

                <Select
                  value={
                    userForm.gender
                  }
                  onValueChange={(
                    value
                  ) =>
                    updateForm(
                      'gender',
                      value
                    )
                  }
                >
                  <SelectTrigger className="w-full">
                    <SelectValue placeholder="Chọn giới tính" />
                  </SelectTrigger>

                  <SelectContent>
                    <SelectItem value="Nam">
                      Nam
                    </SelectItem>

                    <SelectItem value="Nữ">
                      Nữ
                    </SelectItem>

                    <SelectItem value="Khác">
                      Khác
                    </SelectItem>
                  </SelectContent>
                </Select>
              </div>
            </div>

            {/* DOB */}
            <div className="space-y-1.5">
              <Label htmlFor="dateOfBirth">
                Ngày sinh
              </Label>

              <Input
                id="dateOfBirth"
                type="date"
                value={
                  userForm.dateOfBirth
                }
                onChange={(event) =>
                  updateForm(
                    'dateOfBirth',
                    event.target.value
                  )
                }
              />
            </div>

            {/* CITY */}
            <div className="space-y-1.5">
              <Label htmlFor="city">
                Thành phố
              </Label>

              <Input
                id="city"
                value={
                  userForm.city
                }
                onChange={(event) =>
                  updateForm(
                    'city',
                    event.target.value
                  )
                }
                placeholder="TP. Hồ Chí Minh"
              />
            </div>

            {/* ADDRESS */}
            <div className="space-y-1.5">
              <Label htmlFor="address">
                Địa chỉ
              </Label>

              <Input
                id="address"
                value={
                  userForm.address
                }
                onChange={(event) =>
                  updateForm(
                    'address',
                    event.target.value
                  )
                }
                placeholder="Nhập địa chỉ..."
              />
            </div>

            {/* ================= */}
            {/* CREATE ONLY */}
            {/* ================= */}
            {!editingUser && (
              <div className="grid gap-4 sm:grid-cols-2">
                {/* STATUS */}
                <div className="space-y-1.5">
                  <Label>
                    Trạng thái
                  </Label>

                  <Select
                    value={
                      userForm.status
                    }
                    disabled={!canUpdateUserStatus}
                    onValueChange={(
                      value
                    ) =>
                      updateForm(
                        'status',
                        value
                      )
                    }
                  >
                    <SelectTrigger className="w-full">
                      <SelectValue />
                    </SelectTrigger>

                    <SelectContent>
                      <SelectItem value="ACTIVE">
                        Hoạt động
                      </SelectItem>

                      <SelectItem value="INACTIVE">
                        Vô hiệu hóa
                      </SelectItem>
                    </SelectContent>
                  </Select>
                </div>

                {/* ROLE */}
                <div className="space-y-1.5">
                  <Label>
                    Vai trò
                  </Label>

                  <Select
                    value={
                      userForm.role
                    }
                    disabled={!canUpdateUserRoles}
                    onValueChange={(
                      value
                    ) =>
                      updateForm(
                        'role',
                        value
                      )
                    }
                  >
                    <SelectTrigger className="w-full">
                      <SelectValue />
                    </SelectTrigger>

                    <SelectContent>
                      {roles.map(
                        (role) => (
                          <SelectItem
                            key={
                              role.id
                            }
                            value={
                              role.name
                            }
                          >
                            {roleMeta[
                              role.name
                            ]?.label ||
                              role.name}
                          </SelectItem>
                        )
                      )}
                    </SelectContent>
                  </Select>
                </div>
              </div>
            )}

            <DialogFooter className="pt-4">
              <Button
                type="button"
                variant="outline"
                disabled={saving}
                onClick={
                  closeForm
                }
              >
                Hủy
              </Button>

              <Button
                type="submit"
                disabled={saving}
              >
                {saving ? (
                  <>
                    <Loader2 className="size-4 animate-spin" />
                    Đang lưu...
                  </>
                ) : editingUser ? (
                  <>
                    <Pencil className="size-4" />
                    Cập nhật
                  </>
                ) : (
                  <>
                    <Plus className="size-4" />
                    Tạo mới
                  </>
                )}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      {/* ===================================== */}
      {/* ROLE MODAL */}
      {/* ===================================== */}
      <Dialog
        open={Boolean(roleUser)}
        onOpenChange={(open) => {
          if (
            !open &&
            !savingRoles
          ) {
            setRoleUser(null);
          }
        }}
      >
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <DialogTitle>
              Phân vai trò
            </DialogTitle>

            <DialogDescription>
              Cập nhật vai trò cho{' '}
              <strong>
                {roleUser?.username}
              </strong>
              .
            </DialogDescription>
          </DialogHeader>

          <div className="space-y-2 py-2">
            {roles.map(
              (role) => {
                const checked =
                  selectedRoles.includes(
                    role.name
                  );

                const meta =
                  roleMeta[
                  role.name
                  ];

                return (
                  <button
                    key={role.id}
                    type="button"
                    disabled={savingRoles}
                    aria-pressed={checked}
                    onClick={() =>
                      toggleRole(
                        role.name
                      )
                    }
                    className={cn(
                      'flex w-full items-center gap-3 rounded-xl border p-3 text-left transition',
                      checked
                        ? 'border-primary bg-primary/5'
                        : 'hover:bg-muted'
                    )}
                  >
                    <span
                      className={cn(
                        'flex size-5 items-center justify-center rounded border',
                        checked
                          ? 'border-primary bg-primary text-primary-foreground'
                          : 'border-border'
                      )}
                    >
                      {checked && (
                        <Check className="size-3.5" />
                      )}
                    </span>

                    <span className="flex-1">
                      <span className="block text-sm font-semibold">
                        {meta?.label ||
                          role.name}
                      </span>

                      <span className="block text-xs text-muted-foreground">
                        {meta?.desc ||
                          'Vai trò hệ thống'}
                      </span>
                    </span>
                  </button>
                );
              }
            )}

            {selectedRoles.length ===
              0 && (
                <p className="text-xs font-medium text-destructive">
                  Người dùng phải có ít
                  nhất một vai trò.
                </p>
              )}
          </div>

          <DialogFooter>
            <Button
              variant="outline"
              disabled={
                savingRoles
              }
              onClick={() =>
                setRoleUser(null)
              }
            >
              Hủy
            </Button>

            <Button
              disabled={
                savingRoles ||
                selectedRoles.length ===
                0
              }
              onClick={
                handleSaveRoles
              }
            >
              {savingRoles ? (
                <>
                  <Loader2 className="size-4 animate-spin" />
                  Đang lưu...
                </>
              ) : (
                <>
                  <Check className="size-4" />
                  Lưu vai trò
                </>
              )}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </>
  );
}
