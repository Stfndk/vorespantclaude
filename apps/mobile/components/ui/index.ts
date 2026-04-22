/**
 * Shared UI component library — single import surface for feature code.
 *
 * Import components from `@/components/ui` rather than the individual files
 * so downstream dependents stay decoupled from our folder structure.
 */

export { AppBar } from "./AppBar";
export { Avatar } from "./Avatar";
export { Badge } from "./Badge";
export { Button } from "./Button";
export { Card } from "./Card";
export { EmptyState } from "./EmptyState";
export { FormField } from "./FormField";
export { Highlight } from "./Highlight";
export { KpiCard } from "./KpiCard";
export { ListItem } from "./ListItem";
export { Modal } from "./Modal";
export { SkeletonLoader } from "./SkeletonLoader";
export { SlaProgressBar } from "./SlaProgressBar";
export { ToastProvider, useToast } from "./Toast";

export type { AppBarProps } from "./AppBar";
export type { AvatarProps, AvatarSize } from "./Avatar";
export type { BadgeProps, BadgeTone } from "./Badge";
export type { ButtonProps, ButtonSize, ButtonVariant } from "./Button";
export type { CardProps } from "./Card";
export type { EmptyStateProps } from "./EmptyState";
export type { FormFieldProps } from "./FormField";
export type { HighlightProps, HighlightTone } from "./Highlight";
export type { KpiCardProps, KpiTrend } from "./KpiCard";
export type { ListItemProps } from "./ListItem";
export type { ModalProps } from "./Modal";
export type { SkeletonLoaderProps } from "./SkeletonLoader";
export type { SlaProgressBarProps } from "./SlaProgressBar";
export type { Toast, ToastContextValue, ToastTone } from "./Toast";
