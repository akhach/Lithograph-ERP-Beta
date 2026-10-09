import Box from '@mui/material/Box';
import Typography from '@mui/material/Typography';

export default function App() {
  return (
    <Box component="main" sx={{ p: 4 }}>
      <Typography variant="h5" component="h1">
        Lithograph ERP — Beta
      </Typography>
      <Typography variant="body2" color="text.secondary" sx={{ mt: 1 }}>
        Repository scaffold. Application features are not built yet.
      </Typography>
    </Box>
  );
}
