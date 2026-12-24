import { definePreset } from '@openng/optimus-ui-themes';
import Nora from '@openng/optimus-ui-themes/nora';

export const trivyOperatorDashboardPreset = definePreset(Nora, {
  semantic: {
    primary: {
      50: '{sky.50}',
      100: '{sky.100}',
      200: '{sky.200}',
      300: '{sky.300}',
      400: '{sky.400}',
      500: '{sky.500}',
      600: '{sky.600}',
      700: '{sky.700}',
      800: '{sky.800}',
      900: '{sky.900}',
      950: '{sky.950}',
    },
    colorScheme: {
      light: {
        surface: {
          0: '#F8F8FD',
          50: '{sky.50}',
          100: '{sky.100}',
          200: '{sky.200}',
          300: '{sky.300}',
          400: '{sky.400}',
          500: '{sky.500}',
          600: '{sky.600}',
          700: '{sky.700}',
          800: '{sky.800}',
          900: '{sky.900}',
          950: '{sky.950}',
        },
        text: { color: '#000000' },
        // selected = a faint tint of the primary color with the normal text (not Nora's solid fill with inverted text)
        highlight: {
          background: 'color-mix(in srgb, var(--p-primary-600) 30%, transparent)',
          focusBackground: 'color-mix(in srgb, var(--p-primary-600) 38%, transparent)',
          color: 'var(--p-text-color)',
          focusColor: 'var(--p-text-color)',
        },
        // hover of menus and options: lighter than the selection, normal text (Nora: solid primary, inverted text)
        navigation: {
          item: {
            focusBackground: 'color-mix(in srgb, var(--p-primary-600) 10%, transparent)',
            focusColor: 'var(--p-text-color)',
            icon: { focusColor: 'var(--p-text-color)' },
          },
        },
      },
      dark: {
        surface: {
          0: '#FDFDFD',
          50: '#EAEDEF',
          100: '#D4DAE0',
          200: '#B8C2CD',
          300: '#9DAAB9',
          400: '#8291A5',
          500: '#677892',
          600: '#4E5F7B',
          700: '#3D4B64',
          800: '#2D374E',
          900: '#2A323D',
          950: '#171E27',
        },
        text: { color: '#ffffff' },
        highlight: {
          background: 'color-mix(in srgb, var(--p-primary-400) 34%, transparent)',
          focusBackground: 'color-mix(in srgb, var(--p-primary-400) 42%, transparent)',
          color: 'var(--p-text-color)',
          focusColor: 'var(--p-text-color)',
        },
        navigation: {
          item: {
            focusBackground: 'color-mix(in srgb, var(--p-primary-400) 16%, transparent)',
            focusColor: 'var(--p-text-color)',
            icon: { focusColor: 'var(--p-text-color)' },
          },
        },
      },
    },
  },
  components: {
    breadcrumb: {
      root: {
        padding: '0',
      },
    },
    button: {
      root: {
        label: {
          fontWeight: 'var(--tod-button-label-font-weight)',
        },
      },
    },
    card: {
      root: {
        shadow: 'var(--tod-card-shadow)',
      },
    },
    datatable: {
      colorScheme: {
        // the hover of a row is lighter than the selection (in dark mode the theme's hover already is)
        light: {
          row: {
            hoverBackground: 'color-mix(in srgb, var(--p-primary-600) 10%, transparent)',
          },
        },
      },
      bodyCell: {
        padding: 'var(--tod-datatable-body-cell-padding)',
      },
      columnTitle: {
        fontWeight: 'var(--tod-datatable-column-title-font-weight)',
      },
      footer: {
        background: 'var(--tod-datatable-footer-cell-background)',
      },
      footerCell: {
        background: 'var(--tod-datatable-footer-cell-background)',
      },
      header: {
        borderWidth: '0 0 1px 0',
      },
      headerCell: {
        padding: 'var(--tod-datatable-header-cell-padding)',
        selectedBackground: 'var(--p-datatable-header-cell-background)',
        selectedColor: 'var(--p-button-text-primary-color)',
        sm: {
          padding: 'var(--tod-datatable-header-cell-padding)',
        },
      },
    },
    dialog: {
      header: {
        padding: '.8rem 1.25rem',
      },
    },
    drawer: {
      header: {
        padding: '0.5rem 0',
      },
      content: {
        padding: '0 0.5rem',
      },
    },
    selectbutton: {
      root: {
        borderRadius: 'var(--tod-selectbutton-border-radius)',
      },
    },
    tabs: {
      tab: {
        padding: 'var(--tod-tabs-tab-padding)',
      },
    },
    tag: {
      root: {
        fontSize: 'var(--tod-tag-font-size)',
        fontWeight: 'var(--tod-tag-font-weight)',
      },
      primary: {
        color: 'var(--p-primary-contrast-color)',
      },
    },
    tieredmenu: {
      item: {
        color: 'var(--p-primary-color)',
        icon: {
          color: 'var(--p-primary-icon-color)',
        },
      },
    },
    togglebutton: {
      // the hover is on the inner pill (styles.scss, p-selectbutton), not on the square around it, which stays as the track;
      // here and not in root, as the base theme sets it per color scheme
      colorScheme: {
        light: { root: { hoverBackground: 'var(--tod-togglebutton-background-border-color)' } },
        dark: { root: { hoverBackground: 'var(--tod-togglebutton-background-border-color)' } },
      },
      icon: {
        checkedColor: 'var(--p-text-color)',
      },
      content: {
        // the checked toggle is a raised pill (a lighter surface and a shadow), not a solid color
        checkedBackground: 'var(--tod-togglebutton-checked-background)',
        checkedShadow: '0px 1px 2px 0 rgba(0, 0, 0, 0.6)',
        borderRadius: 'var(--tod-selectbutton-border-radius)',
        padding: '0.25rem 0.625rem',
        // every select button of the app is small: the same padding as the default size
        sm: {
          padding: '0.25rem 0.625rem',
        },
      },
      root: {
        background: 'var(--tod-togglebutton-background-border-color)',
        checkedBackground: 'var(--tod-togglebutton-background-border-color)',
        checkedColor: 'var(--p-text-color)',
        borderColor: 'var(--tod-selectbutton-border-color)',
        checkedBorderColor: 'var(--tod-selectbutton-border-color)',
        disabledBorderColor: 'var(--tod-selectbutton-border-color)',
        transitionDuration: '.5s',
        borderRadius: '4px',
        fontWeight: '500',
        padding: '.20rem .20rem',
        sm: {
          padding: '.20rem .20rem',
        },
      },
    },
  },
});
