-- CHECK expressions must also reject SQL NULL, not merely invalid non-null values.
alter table public.jj_plan_definitions add constraint jj_plan_definitions_duration_complete
 check ((calendar_months is null) <> (trial_days is null));
