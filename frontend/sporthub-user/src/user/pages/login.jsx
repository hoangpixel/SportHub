import { useLocation } from 'react-router-dom';
import { ModernAuthSlider } from '../components/ModernAuthSlider';

export default function UserLoginPage() {
  const { pathname } = useLocation();
  return <ModernAuthSlider initialSignUp={pathname.includes('register')} />;
}
