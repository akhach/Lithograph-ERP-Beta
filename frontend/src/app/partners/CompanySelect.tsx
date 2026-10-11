import { useEffect, useRef, useState } from 'react';
import Autocomplete from '@mui/material/Autocomplete';
import TextField from '@mui/material/TextField';
import { failureMessage } from '../api/client';
import { partnerPageSize, type PartnerCompany, type PartnersClient } from './partnersClient';

type CompanyChoice =
  | { kind: 'all' | 'independent' | 'none' | 'more' }
  | { kind: 'company'; id: string; name: string; isActive: boolean };

type PinnedCompany = { id: string; name: string; isActive: boolean };

const allChoice: CompanyChoice = { kind: 'all' };
const independentChoice: CompanyChoice = { kind: 'independent' };
const noneChoice: CompanyChoice = { kind: 'none' };
const moreChoice: CompanyChoice = { kind: 'more' };

function companyChoice(company: PinnedCompany): CompanyChoice {
  return { kind: 'company', id: company.id, name: company.name, isActive: company.isActive };
}

function choiceLabel(choice: CompanyChoice): string {
  switch (choice.kind) {
    case 'all':
      return 'All companies';
    case 'independent':
      return 'Independent';
    case 'none':
      return 'None';
    case 'more':
      return 'Load more';
    case 'company':
      return choice.isActive ? choice.name : `${choice.name} (inactive)`;
  }
}

function sameChoice(left: CompanyChoice, right: CompanyChoice): boolean {
  if (left.kind !== right.kind) {
    return false;
  }
  if (left.kind === 'company' && right.kind === 'company') {
    return left.id === right.id;
  }
  return true;
}

export function CompanySelect({
  mode,
  selectedId,
  independent = false,
  pinned = null,
  disabled = false,
  client,
  onSelect,
}: {
  mode: 'filter' | 'link';
  selectedId: string;
  independent?: boolean;
  pinned?: PinnedCompany | null;
  disabled?: boolean;
  client: PartnersClient;
  onSelect: (selection: { id: string; independent: boolean }) => void;
}) {
  const [open, setOpen] = useState(false);
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [loaded, setLoaded] = useState<PartnerCompany[]>([]);
  const [total, setTotal] = useState(0);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [chosen, setChosen] = useState<PinnedCompany | null>(pinned);
  const skipClose = useRef(false);

  useEffect(() => {
    if (!open) {
      return;
    }
    let cancelled = false;
    const delay = search.trim().length === 0 ? 0 : 300;
    const handle = window.setTimeout(() => {
      void client.listCompanies({
        search,
        role: 'all',
        stage: 'all',
        active: mode === 'link' ? 'active' : 'all',
        page,
        pageSize: partnerPageSize,
      }).then(
        (result) => {
          if (cancelled) {
            return;
          }
          setLoaded((current) => (
            page === 1
              ? result.items
              : [...current, ...result.items.filter((item) => !current.some((existing) => existing.id === item.id))]
          ));
          setTotal(result.total);
          setLoadError(null);
        },
        (error: unknown) => {
          if (!cancelled) {
            setLoadError(failureMessage(error));
          }
        },
      );
    }, delay);
    return () => {
      cancelled = true;
      window.clearTimeout(handle);
    };
  }, [client, mode, open, page, search]);

  const selected = loaded.find((company) => company.id === selectedId)
    ?? (chosen?.id === selectedId ? chosen : null)
    ?? (pinned?.id === selectedId ? pinned : null);
  const value: CompanyChoice = mode === 'filter'
    ? independent ? independentChoice : selected ? companyChoice(selected) : allChoice
    : selected ? companyChoice(selected) : noneChoice;
  const options: CompanyChoice[] = mode === 'filter' ? [allChoice, independentChoice] : [noneChoice];
  const outside = [pinned, selected].filter((company): company is PinnedCompany =>
    company !== null && company !== undefined && !loaded.some((item) => item.id === company.id));
  for (const company of outside) {
    if (!options.some((option) => option.kind === 'company' && option.id === company.id)) {
      options.push(companyChoice(company));
    }
  }
  for (const company of loaded) {
    if (mode === 'link' && !company.isActive) {
      continue;
    }
    options.push(companyChoice(company));
  }
  if (open && loaded.length < total) {
    options.push(moreChoice);
  }
  const inactiveLink = mode === 'link' && value.kind === 'company' && !value.isActive;
  const label = choiceLabel(value);
  const [inputValue, setInputValue] = useState(label);
  if (!open && inputValue !== label) {
    setInputValue(label);
  }

  function closeList() {
    setOpen(false);
    setSearch('');
    setPage(1);
    setLoaded([]);
    setTotal(0);
  }

  return (
    <Autocomplete
      open={open}
      onOpen={() => {
        setOpen(true);
        setInputValue('');
        setSearch('');
        setPage(1);
      }}
      onClose={(_, reason) => {
        if (reason === 'selectOption' && skipClose.current) {
          skipClose.current = false;
          return;
        }
        closeList();
      }}
      options={options}
      value={value}
      inputValue={inputValue}
      disabled={disabled}
      size="small"
      sx={{ minWidth: mode === 'filter' ? 220 : undefined }}
      isOptionEqualToValue={sameChoice}
      getOptionLabel={choiceLabel}
      filterOptions={(shown) => shown}
      onInputChange={(_, next, reason) => {
        if (reason === 'input' || reason === 'clear') {
          setInputValue(next);
          setSearch(next);
          setPage(1);
        }
      }}
      onChange={(_, option) => {
        if (!option || option.kind === 'all' || option.kind === 'none') {
          onSelect({ id: '', independent: false });
          return;
        }
        if (option.kind === 'more') {
          skipClose.current = true;
          setPage((current) => current + 1);
          return;
        }
        if (option.kind === 'independent' || option.kind !== 'company') {
          if (option.kind === 'independent') {
            onSelect({ id: '', independent: true });
          }
          return;
        }
        const match = loaded.find((company) => company.id === option.id) ?? (pinned?.id === option.id ? pinned : null);
        if (match) {
          setChosen(match);
        }
        onSelect({ id: option.id, independent: false });
      }}
      renderInput={(params) => (
        <TextField
          {...params}
          label="Company"
          helperText={
            loadError
            ?? (mode === 'link'
              ? inactiveLink
                ? 'This company is inactive. The existing link stays until you choose another company. New links use active companies.'
                : 'New links use active companies.'
              : undefined)
          }
        />
      )}
    />
  );
}
