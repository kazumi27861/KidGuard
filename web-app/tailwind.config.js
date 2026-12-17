/** @type {import('tailwindcss').Config} */
export default {
  darkMode: 'class',
  content: ['./index.html', './src/**/*.{ts,tsx}'],
  theme: {
    extend: {
      fontFamily: {
        sans: ['"Be Vietnam Pro"', 'system-ui', '-apple-system', 'sans-serif'],
      },
      colors: {
        kg: {
          lightBg: '#F5F7FB',
          lightBorder: '#E6ECF5',
          lightSubtle: '#EEF2F9',
          darkBg: '#090F1D',
          darkSurface: '#131C2E',
          darkSubtle: '#1D2940',
          darkBorder: '#26344E',
          accent: '#4338CA',
          accentDark: '#6366F1',
          emerald: '#10B981',
          amber: '#F59E0B',
          coral: '#EF4444',
        },
      },
    },
  },
  plugins: [],
};
